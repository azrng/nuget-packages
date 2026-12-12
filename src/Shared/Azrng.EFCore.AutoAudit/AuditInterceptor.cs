using System.Runtime.ExceptionServices;
using System.Transactions;
using Microsoft.Extensions.Logging;
using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Storage;
using Azrng.EFCore.AutoAudit.Config;
using Azrng.EFCore.AutoAudit.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.EFCore.AutoAudit;

/// <summary>
/// 审计拦截器，用于在实体保存前和保存后记录审计日志（如用户操作、修改内容等）。
/// </summary>
public class AuditInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor, IDbCommandInterceptor
{
    /// <summary>
    /// 敏感属性名称集合，这些属性的值不会被记录到审计日志中
    /// </summary>
    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
                                                                  {
                                                                      "Password",
                                                                      "PasswordHash",
                                                                      "Token",
                                                                      "Secret",
                                                                      "Key",
                                                                      "ApiKey",
                                                                      "AccessToken",
                                                                      "RefreshToken",
                                                                      "PrivateKey",
                                                                      "PublicKey",
                                                                      "CreditCard",
                                                                      "SSN",
                                                                      "SocialSecurityNumber",
                                                                      "Pin",
                                                                      "Otp",
                                                                      "VerificationCode"
                                                                  };

    private readonly IServiceProvider _services;
    private readonly AuditConfigOptions _options;
    private readonly ConditionalWeakTable<DbContext, PendingSave> _pending = new();
    private readonly ConditionalWeakTable<DbContext, DeferredBatch> _deferred = new();

    // 驱动可能复用 DbTransaction 对象。直接释放事务也可能没有显式回滚通知。
    private sealed class DeferredBatch(Guid transactionId)
    {
        internal Guid TransactionId { get; } = transactionId;
        internal List<DeferredWrite> Writes { get; } = new();
        internal Stack<int> Savepoints { get; } = new();
        internal bool AmbiguousRollback { get; set; }
    }

    // 延迟写入只保留快照和存储注册顺序，不持有已经释放的作用域或实体。
    private sealed record DeferredWrite(int StoreIndex, AuditEntryDto[] Entries);

    public AuditInterceptor(IServiceProvider serviceProvider)
    {
        _services = serviceProvider;
        _options = serviceProvider.GetRequiredService<AuditConfigOptions>();
    }

    internal static bool IsSensitiveProperty(string name) =>
        SensitiveProperties.Contains(name.Replace("_", string.Empty, StringComparison.Ordinal));

    private sealed class PendingSave(List<InternalAuditEntryDto> entries, string? user)
    {
        public List<InternalAuditEntryDto> Entries { get; } = entries;
        public string? User { get; } = user;
        public bool HasCommand { get; set; }
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        PrepareAsync(eventData.Context, result.HasResult).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await PrepareAsync(eventData.Context, result.HasResult).ConfigureAwait(false);
        return result;
    }

    private async ValueTask PrepareAsync(DbContext? context, bool suppressed)
    {
        if (context == null) return;
        _pending.Remove(context);
        if (suppressed) return;

        var entries = new List<InternalAuditEntryDto>();
        if (AuditConfig.AuditEnabled)
        {
            foreach (var entry in context.ChangeTracker.Entries())
            {
                if (entry.State is EntityState.Unchanged or EntityState.Detached ||
                    _options.EntityFilters.Any(filter => !filter(entry)))
                    continue;
                entries.Add(new InternalAuditEntryDto(entry, _options));
            }
        }

        // 身份解析失败必须发生在业务写入前。单例工厂的存储仍使用独立作用域。
        string? user = null;
        if (entries.Count > 0)
        {
            var provider = _options.GetOperationProvider(context);
            await using var scope = provider == null ? CreateOperationScope() : null;
            user = _options.UserIdProviderFactory?.Invoke(provider ?? scope?.ServiceProvider ?? _services).GetUserId();
        }
        _pending.Add(context, new PendingSave(entries, user));
    }

    // 后续拦截器可用非零结果抑制整个保存。不能依赖实体状态，因为调用方可能使用 SaveChanges(false)。
    InterceptionResult<DbCommand> IDbCommandInterceptor.CommandCreating(CommandCorrelatedEventData data,
        InterceptionResult<DbCommand> result)
    {
        if (data.CommandSource == CommandSource.SaveChanges && data.Context != null &&
            _pending.TryGetValue(data.Context, out var save))
            save.HasCommand = true;
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        CompleteAsync(eventData.Context, result).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        await CompleteAsync(eventData.Context, result).ConfigureAwait(false);
        return result;
    }

    private async Task CompleteAsync(DbContext? context, int result)
    {
        if (context == null || !_pending.TryGetValue(context, out var save)) return;
        _pending.Remove(context);
        if (result == 0 || save.Entries.Count == 0 || !AuditConfig.AuditEnabled) return;
        var relational = context.Database.IsRelational();
        if (relational && !save.HasCommand) return;

        var now = DateTimeOffset.UtcNow;
        foreach (var entry in save.Entries) entry.Complete(save.User, now);
        AuditEntryDto[] entries = save.Entries.ToArray();
        var transaction = relational ? context.Database.CurrentTransaction : null;
        if (transaction == null && relational && Transaction.Current is { } ambient)
        {
            PublishAfterCommit(ambient, entries, _options.RootProvider);
            return;
        }

        await using var scope = CreateOperationScope();
        var stores = (scope?.ServiceProvider ?? _services).GetServices<IAuditStore>().ToArray();
        if (transaction == null)
        {
            await PublishAsync(stores, entries).ConfigureAwait(false);
            return;
        }

        for (var i = 0; i < stores.Length; i++)
        {
            if (stores[i] is AuditRecordsDbContextStore store && store.CanEnlist(context))
                await store.SaveEnlistedAsync(entries, transaction.GetDbTransaction()).ConfigureAwait(false);
            else
                GetBatch(context, transaction.TransactionId).Writes.Add(new DeferredWrite(i, entries));
        }
    }

    private DeferredBatch GetBatch(DbContext context, Guid transactionId)
    {
        if (_deferred.TryGetValue(context, out var batch) && batch.TransactionId == transactionId) return batch;
        batch = new DeferredBatch(transactionId);
        _deferred.AddOrUpdate(context, batch);
        return batch;
    }

    private static void PublishAfterCommit(Transaction transaction, AuditEntryDto[] entries, IServiceProvider root)
    {
        // 环境事务可能晚于原请求作用域结束。回调中不保留原上下文和作用域服务。
        transaction.TransactionCompleted += (_, args) =>
        {
            if (args.Transaction?.TransactionInformation.Status != TransactionStatus.Committed) return;
            try
            {
                using var suppressed = new TransactionScope(TransactionScopeOption.Suppress,
                    TransactionScopeAsyncFlowOption.Enabled);
                PublishInNewScopeAsync(root, entries).GetAwaiter().GetResult();
            }
            catch (Exception error)
            {
                // 事务已结束，抛异常可能阻断其他完成通知。
                root.GetService<ILogger<AuditInterceptor>>()?.LogError(error, "环境事务提交后审计写入失败，共 {Count} 条", entries.Length);
            }
        };
    }

    private static async Task PublishInNewScopeAsync(IServiceProvider root, AuditEntryDto[] entries)
    {
        await using var scope = root.CreateAsyncScope();
        var stores = scope.ServiceProvider.GetServices<IAuditStore>().ToArray();
        await PublishAsync(stores, entries).ConfigureAwait(false);
    }

    private static Task PublishAsync(IAuditStore[] stores, AuditEntryDto[] entries) =>
        PublishAsync(stores, stores.Select((_, index) => new DeferredWrite(index, entries)));

    private static async Task PublishAsync(IAuditStore[] stores, IEnumerable<DeferredWrite> writes)
    {
        List<Exception>? errors = null;
        foreach (var write in writes)
        {
            try
            {
                await stores[write.StoreIndex].SaveAsync(write.Entries).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                (errors ??= new()).Add(error);
            }
        }

        if (errors == null) return;
        if (errors.Count == 1) ExceptionDispatchInfo.Capture(errors[0]).Throw();
        throw new AggregateException("多个审计写入失败，业务可能已经提交。", errors);
    }

    private AsyncServiceScope? CreateOperationScope() =>
        ReferenceEquals(_services, _options.RootProvider) ? _services.CreateAsyncScope() : null;

    private async Task FlushAsync(TransactionEndEventData eventData)
    {
        var context = eventData.Context;
        if (context == null || !_deferred.TryGetValue(context, out var batch)) return;
        _deferred.Remove(context);
        if (batch.TransactionId != eventData.TransactionId || batch.Writes.Count == 0) return;

        await using var scope = CreateOperationScope();
        var stores = (scope?.ServiceProvider ?? _services).GetServices<IAuditStore>().ToArray();
        await PublishAsync(stores, batch.Writes).ConfigureAwait(false);
    }

    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
        => FlushAsync(eventData).GetAwaiter().GetResult();

    Task IDbTransactionInterceptor.TransactionCommittedAsync(DbTransaction transaction,
        TransactionEndEventData eventData, CancellationToken cancellationToken) => FlushAsync(eventData);

    // EF Core 8/9 的事务事件没有保存点名称。自动保存点只覆盖当前 SaveChanges，
    // 此时尚未追加延迟记录。只有用户显式创建的保存点需要记住写入位置。
    private void MarkSavepoint(TransactionEventData data)
    {
        if (data.Context == null || _pending.TryGetValue(data.Context, out _)) return;
        var batch = GetBatch(data.Context, data.TransactionId);
        batch.Savepoints.Push(batch.Writes.Count);
    }

    private void RestoreSavepoint(TransactionEventData data)
    {
        if (data.Context == null || _pending.TryGetValue(data.Context, out _) ||
            !_deferred.TryGetValue(data.Context, out var batch) || batch.TransactionId != data.TransactionId)
            return;

        if (!batch.Savepoints.TryPeek(out var count)) return;
        // 多个活动位置不同时无法判断回滚到了哪个保存点，不能猜测并发出错误审计。
        if (batch.Savepoints.Any(position => position != count))
            batch.AmbiguousRollback = true;
        else
            batch.Writes.RemoveRange(count, batch.Writes.Count - count);
    }

    private void ReleaseSavepoint(TransactionEventData data)
    {
        if (data.Context != null && !_pending.TryGetValue(data.Context, out _) &&
            _deferred.TryGetValue(data.Context, out var batch) && batch.TransactionId == data.TransactionId)
            batch.Savepoints.TryPop(out _);
    }

    private InterceptionResult CheckCommit(TransactionEventData data, InterceptionResult result)
    {
        if (data.Context != null && _deferred.TryGetValue(data.Context, out var batch) &&
            batch.TransactionId == data.TransactionId && batch.AmbiguousRollback)
            throw new InvalidOperationException("无法确定嵌套保存点的回滚范围，请回滚整个事务。使用延迟审计时请只保留一个活动保存点。");
        return result;
    }

    void IDbTransactionInterceptor.CreatedSavepoint(DbTransaction transaction, TransactionEventData data)
        => MarkSavepoint(data);

    Task IDbTransactionInterceptor.CreatedSavepointAsync(DbTransaction transaction, TransactionEventData data,
        CancellationToken cancellationToken)
    {
        MarkSavepoint(data);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.RolledBackToSavepoint(DbTransaction transaction, TransactionEventData data)
        => RestoreSavepoint(data);

    Task IDbTransactionInterceptor.RolledBackToSavepointAsync(DbTransaction transaction, TransactionEventData data,
        CancellationToken cancellationToken)
    {
        RestoreSavepoint(data);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.ReleasedSavepoint(DbTransaction transaction, TransactionEventData data)
        => ReleaseSavepoint(data);

    Task IDbTransactionInterceptor.ReleasedSavepointAsync(DbTransaction transaction, TransactionEventData data,
        CancellationToken cancellationToken)
    {
        ReleaseSavepoint(data);
        return Task.CompletedTask;
    }

    InterceptionResult IDbTransactionInterceptor.TransactionCommitting(DbTransaction transaction,
        TransactionEventData data, InterceptionResult result) => CheckCommit(data, result);

    ValueTask<InterceptionResult> IDbTransactionInterceptor.TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData data, InterceptionResult result, CancellationToken cancellationToken)
        => ValueTask.FromResult(CheckCommit(data, result));

    private void DiscardTransaction(DbContext? context)
    {
        if (context != null) _deferred.Remove(context);
    }

    void IDbTransactionInterceptor.TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
        => DiscardTransaction(eventData.Context);

    Task IDbTransactionInterceptor.TransactionRolledBackAsync(DbTransaction transaction,
        TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        DiscardTransaction(eventData.Context);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData)
        => DiscardTransaction(eventData.Context);

    Task IDbTransactionInterceptor.TransactionFailedAsync(DbTransaction transaction,
        TransactionErrorEventData eventData, CancellationToken cancellationToken)
    {
        DiscardTransaction(eventData.Context);
        return Task.CompletedTask;
    }

    private void Discard(DbContext? context)
    {
        if (context != null) _pending.Remove(context);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData,
        CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }
}
