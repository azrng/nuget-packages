using Azrng.EFCore.AutoAudit.Domain;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace Azrng.EFCore.AutoAudit.Service;

internal sealed class AuditRecordsDbContextStore(AuditRecordsDbContext dbContext,
    DbContextOptions<AuditRecordsDbContext> options) : IAuditStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    internal bool CanEnlist(DbContext business)
    {
        if (!dbContext.Database.IsRelational() || business.Database.ProviderName != dbContext.Database.ProviderName)
            return false;

        var connection = business.Database.GetDbConnection();
        if (ReferenceEquals(connection, dbContext.Database.GetDbConnection())) return true;

        // 不同连接的 SQLite 私有内存库即使连接串相同，也不共享数据。
        var connectionString = business.Database.GetConnectionString();
        return !string.IsNullOrWhiteSpace(connectionString) &&
               connection.DataSource != ":memory:" &&
               !connectionString.Contains(":memory:", StringComparison.OrdinalIgnoreCase) &&
               !connectionString.Contains("Mode=Memory", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(connectionString, dbContext.Database.GetConnectionString(), StringComparison.Ordinal);
    }

    internal async Task SaveEnlistedAsync(ICollection<AuditEntryDto> entries, DbTransaction transaction)
    {
        // 单独创建上下文，借用业务连接和事务，避免改变注入的审计上下文的连接所有权。
        await using var enlisted = new AuditRecordsDbContext(options);
        enlisted.Database.SetDbConnection(transaction.Connection!, contextOwnsConnection: false);
        await enlisted.Database.UseTransactionAsync(transaction).ConfigureAwait(false);
        enlisted.AuditRecords.AddRange(entries.Select(entry => entry.ToAuditRecord()));
        await enlisted.SaveChangesAsync().ConfigureAwait(false);
    }

    public async Task SaveAsync(ICollection<AuditEntryDto> auditEntries)
    {
        if (auditEntries.Count == 0) return;

        // 同一作用域可以有多个业务上下文，但审计上下文不能并发写入。
        var records = auditEntries.Select(entry => entry.ToAuditRecord()).ToArray();
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            dbContext.AuditRecords.AddRange(records);
            try
            {
                await dbContext.SaveChangesAsync().ConfigureAwait(false);
            }
            finally
            {
                foreach (var record in records)
                    dbContext.Entry(record).State = EntityState.Detached;
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
