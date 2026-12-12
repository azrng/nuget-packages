using Azrng.Core.Model;
using Azrng.EFCore.AutoAudit.Domain;
using Azrng.EFCore.AutoAudit.Service;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.EFCore.AutoAudit.Test;

[Collection("审计开关")]
public class PostgresAuditTests
{
    private sealed class PostgresFactAttribute : FactAttribute
    {
        public const string Variable = "AZRNG_AUTOAUDIT_PG_CONNECTION";

        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
                Skip = $"请设置 {Variable} 指向独立 PostgreSQL 测试库";
        }
    }

    [PostgresFact]
    public async Task BlazorFactory_AuditUsesBusinessTransaction_AndIsolatesParallelSaves()
    {
        var connection = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable)!;
        var services = new ServiceCollection();
        services.AddEntityFrameworkFactory<AppContext>(o => o.ConnectionString = connection,
            dbContextOptionBuild: (sp, options) => options.AddAuditInterceptor(sp))
            .AddBlazorUnitOfWork<AppContext>();
        services.AddEFCoreAutoAudit(c => c.WithAuditRecordsDbContextStore(o => o.UseNpgsql(connection)),
            DatabaseType.PostgresSql);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        host.GetRequiredService<IStartupFilter>().Configure(_ => { })(null!);
        await using var scope = host.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IUnitOfWorkFactory<AppContext>>();
        var logs = scope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        var name = Guid.NewGuid().ToString("N");

        await using var app = await factory.CreateAsync();
        await app.DbContext.Database.OpenConnectionAsync();
        await app.ExecuteSqlCommandAsync("create temp table audit_sample(id serial primary key, name text, password text)");
        await using (var tx = await app.BeginTransactionScopeAsync())
        {
            app.DbContext.Add(new Row { Name = name });
            await app.SaveChangesAsync();
            Assert.Equal(1L, await app.ExecuteScalarAsync(
                "select count(*) from audit_record where new_value like @name",
                new Npgsql.NpgsqlParameter("name", $"%{name}%")));
            Assert.False(await logs.AuditRecords.AnyAsync(r => r.NewValue!.Contains(name)));
            await tx.RollbackAsync();
        }

        Assert.False(await logs.AuditRecords.AnyAsync(r => r.NewValue!.Contains(name)));
        Assert.Empty(await app.DbContext.Set<Row>().AsNoTracking().ToListAsync());

        async Task InsertAsync(string value)
        {
            await using var work = await factory.CreateAsync();
            await using var tx = await work.BeginTransactionScopeAsync();
            await work.ExecuteSqlCommandAsync("create temp table audit_sample(id serial primary key, name text, password text) on commit drop");
            work.DbContext.Add(new Row { Name = value });
            await work.SaveChangesAsync();
            await tx.CommitAsync();
        }

        await Task.WhenAll(InsertAsync(name + "A"), InsertAsync(name + "B"));
        var records = await logs.AuditRecords.AsNoTracking().Where(r => r.NewValue!.Contains(name)).ToListAsync();
        Assert.Equal(2, records.Count);
        Assert.Contains(records, r => r.NewValue!.Contains(name + "A"));
        Assert.Contains(records, r => r.NewValue!.Contains(name + "B"));
        Assert.All(records, r => Assert.DoesNotContain("marker", r.NewValue));
    }

    [PostgresFact]
    public async Task DisposedTransaction_CannotReplayIntoNextCommitOnSameConnection()
    {
        var connection = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable)!;
        var store = new CountingStore();
        var services = new ServiceCollection();
        services.AddEntityFrameworkFactory<AppContext>(o => o.ConnectionString = connection,
            dbContextOptionBuild: (sp, options) => options.AddAuditInterceptor(sp))
            .AddBlazorUnitOfWork<AppContext>();
        services.AddEFCoreAutoAudit(c => c.WithStore(store), DatabaseType.PostgresSql);
        await using var host = services.BuildServiceProvider(validateScopes: true);
        await using var scope = host.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IUnitOfWorkFactory<AppContext>>();
        await using var app = await factory.CreateAsync();
        await app.DbContext.Database.OpenConnectionAsync();
        await app.ExecuteSqlCommandAsync("create temp table audit_sample(id serial primary key, name text, password text)");
        await using (var discarded = await app.DbContext.Database.BeginTransactionAsync())
        {
            app.DbContext.Add(new Row { Name = "discarded" });
            await app.SaveChangesAsync();
        }

        await using (var committed = await app.DbContext.Database.BeginTransactionAsync())
        {
            app.DbContext.Add(new Row { Name = "committed" });
            await app.SaveChangesAsync();
            await committed.CommitAsync();
        }
        Assert.Equal(1, store.Count);
    }

    private sealed class CountingStore : IAuditStore
    {
        internal int Count { get; private set; }

        public Task SaveAsync(ICollection<AuditEntryDto> auditEntries)
        {
            Count += auditEntries.Count;
            return Task.CompletedTask;
        }
    }

    private sealed class AppContext(DbContextOptions<AppContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Row>().ToTable("audit_sample");
    }

    private sealed class Row
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Password { get; set; } = "marker";
    }
}
