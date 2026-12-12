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
public class AuditInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    /// <summary>
    /// 敏感属性名称集合，这些属性的值不会被记录到审计日志中
    /// </summary>
    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
                                                                  {
                                                                      "Password",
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
    private readonly ConditionalWeakTable<DbContext, List<InternalAuditEntryDto>> _pending = new();
    private readonly ConditionalWeakTable<DbContext, DeferredBatch> _deferred = new();

    // 驱动可能复用 DbTransaction 对象。直接释放事务也可能没有显式回滚通知。
    private sealed class DeferredBatch(Guid transactionId)
    {
        internal Guid TransactionId { get; } = transactionId;
        internal List<DeferredWrite> Writes { get; } = new();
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

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Prepare(eventData.Context, result.HasResult);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Prepare(eventData.Context, result.HasResult);
        return ValueTask.FromResult(result);
    }

    private void Prepare(DbContext? context, bool suppressed)
    {
        if (context == null) return;
        _pending.Remove(context);
        if (suppressed || !AuditConfig.AuditEnabled) return;

        var entries = new List<InternalAuditEntryDto>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached ||
                _options.EntityFilters.Any(filter => !filter(entry)))
                continue;
            entries.Add(new InternalAuditEntryDto(entry, _options));
        }

        if (entries.Count > 0) _pending.Add(context, entries);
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
        if (context == null || !_pending.TryGetValue(context, out var pending)) return;
        _pending.Remove(context);
        if (result == 0 || !AuditConfig.AuditEnabled) return;

        // 普通 DbContext 沿用当前请求作用域。单例工厂只能在操作内解析作用域服务。
        await using var scope = CreateOperationScope();
        var services = scope?.ServiceProvider ?? _services;
        var user = _options.UserIdProviderFactory?.Invoke(services).GetUserId();
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in pending) entry.Complete(user, now);

        var entries = pending.Cast<AuditEntryDto>().ToArray();
        var transaction = context.Database.IsRelational() ? context.Database.CurrentTransaction : null;
        var stores = services.GetServices<IAuditStore>().ToArray();
        for (var i = 0; i < stores.Length; i++)
        {
            if (transaction == null)
                await stores[i].SaveAsync(entries).ConfigureAwait(false);
            else if (stores[i] is AuditRecordsDbContextStore store && store.CanEnlist(context))
                await store.SaveEnlistedAsync(entries, transaction.GetDbTransaction()).ConfigureAwait(false);
            else
            {
                if (!_deferred.TryGetValue(context, out var batch) || batch.TransactionId != transaction.TransactionId)
                {
                    batch = new DeferredBatch(transaction.TransactionId);
                    _deferred.AddOrUpdate(context, batch);
                }
                batch.Writes.Add(new DeferredWrite(i, entries));
            }
        }
    }

    private AsyncServiceScope? CreateOperationScope() =>
        ReferenceEquals(_services, _options.RootProvider) ? _services.CreateAsyncScope() : null;

    private async Task FlushAsync(TransactionEndEventData eventData)
    {
        var context = eventData.Context;
        if (context == null || !_deferred.TryGetValue(context, out var batch)) return;
        _deferred.Remove(context);
        if (batch.TransactionId != eventData.TransactionId) return;

        await using var scope = CreateOperationScope();
        var stores = (scope?.ServiceProvider ?? _services).GetServices<IAuditStore>().ToArray();
        foreach (var write in batch.Writes)
            await stores[write.StoreIndex].SaveAsync(write.Entries).ConfigureAwait(false);
    }

    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
        => FlushAsync(eventData).GetAwaiter().GetResult();

    Task IDbTransactionInterceptor.TransactionCommittedAsync(DbTransaction transaction,
        TransactionEndEventData eventData, CancellationToken cancellationToken) => FlushAsync(eventData);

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
