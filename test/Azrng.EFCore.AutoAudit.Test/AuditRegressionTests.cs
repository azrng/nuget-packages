using Azrng.Core.Model;
using Azrng.EFCore.AutoAudit.Config;
using Azrng.EFCore.AutoAudit.Domain;
using Azrng.EFCore.AutoAudit.Service;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.EFCore.AutoAudit.Test;

// 开关是兼容旧用户的全局 API，测试不能与使用该开关的其他类并发。
[CollectionDefinition("审计开关", DisableParallelization = true)]
public class AuditCollection { }

[Collection("审计开关")]
public class AuditRegressionTests
{
    private static ServiceProvider Host(Action<IAuditConfigBuilder> configure, DatabaseType type = DatabaseType.Sqlite)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddEFCoreAutoAudit(configure, type);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private static App Open(IServiceProvider sp, SaveChangesInterceptor? pause = null)
    {
        var options = new DbContextOptionsBuilder<App>().UseSqlite("Data Source=:memory:");
        options.AddAuditInterceptor(sp);
        if (pause != null) options.AddInterceptors(pause);
        var db = new App(options.Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task SensitiveData_IsAbsentFromPersistedValues_AndTemporaryKeysArePopulated()
    {
        using var host = Host(x => x.WithAuditRecordsDbContextStore(o => o.UseSqlite("Data Source=:memory:")));
        using var scope = host.CreateScope();
        var logs = scope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        await logs.Database.OpenConnectionAsync();
        await logs.Database.EnsureCreatedAsync();
        using var db = Open(scope.ServiceProvider);
        var item = new Item { Name = "visible", Password = "marker1", OtherValue = "marker2" };
        db.Add(item);
        await db.SaveChangesAsync();
        item.Password = "marker3";
        item.Name = "changed";
        await db.SaveChangesAsync();
        db.Remove(item);
        await db.SaveChangesAsync();
        var records = await logs.AuditRecords.AsNoTracking().ToListAsync();
        Assert.Equal(3, records.Count);
        Assert.All(records, record =>
        {
            Assert.DoesNotContain("marker", record.NewValue + record.OriginValue + record.ObjectId);
            Assert.Contains("1", record.ObjectId);
        });
        db.Add(new OnlyKey());
        await db.SaveChangesAsync();
        var generated = await logs.AuditRecords.SingleAsync(x => x.TableName == nameof(OnlyKey));
        Assert.Equal("{\"id\":1}", generated.NewValue);
        Assert.Equal(generated.ObjectId, generated.NewValue);
    }

    [Fact]
    public async Task TwoContextsInOneScope_DoNotOverwriteOrReplayEntries()
    {
        var store = new Capture();
        using var host = Host(x => x.WithStore(store));
        using var scope = host.CreateScope();
        var pause = new Pause();
        using var a = Open(scope.ServiceProvider, pause);
        using var b = Open(scope.ServiceProvider);
        a.Add(new Item { Name = "A" });
        b.Add(new Item { Name = "B" });
        var save = a.SaveChangesAsync();
        await pause.Ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try { await b.SaveChangesAsync(); }
        finally { pause.Resume.TrySetResult(); }
        await save;
        try
        {
            AuditConfig.DisableAudit();
            b.Add(new Item { Name = "disabled" });
            await b.SaveChangesAsync();
        }
        finally { AuditConfig.EnableAudit(); }
        Assert.Equal(new[] { "B", "A" }, store.Names);
    }

    [Fact]
    public void Filters_AreScopedToTheContainerAndEntity()
    {
        var store = new Capture();
        using var first = Host(x => x.WithStore(store).IgnoreProperty<Item>(i => i.Name));
        using var scope = first.CreateScope();
        using var db = Open(scope.ServiceProvider);
        db.Add(new Other { Name = "other" });
        db.SaveChanges();
        using var second = Host(x => x.WithStore(new Capture()));
        db.Add(new Item { Name = "hidden" });
        db.SaveChanges();
        Assert.Equal(new string?[] { "other", null }, store.Names);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CustomStore_ObservesOnlyCommittedTransactions(bool asyncCommit)
    {
        var store = new Capture();
        using var host = Host(x => x.WithStore(store));
        using var scope = host.CreateScope();
        using var db = Open(scope.ServiceProvider);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Add(new Item { Name = "rolled back" });
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        Assert.Empty(store.Names);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Add(new Item { Name = "first" });
            db.SaveChanges();
            db.Add(new Item { Name = "second" });
            await db.SaveChangesAsync();
            Assert.Empty(store.Names);
            if (asyncCommit) await tx.CommitAsync();
            else tx.Commit();
        }
        Assert.Equal(new[] { "first", "second" }, store.Names);
    }

    [Fact]
    public async Task SeparateDatabase_WritesOnlyAfterCommit_WithoutReplayingFailedSaves()
    {
        using var host = Host(x => x.WithAuditRecordsDbContextStore(o => o.UseSqlite("Data Source=:memory:")));
        using var scope = host.CreateScope();
        var logs = scope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        await logs.Database.OpenConnectionAsync();
        await logs.Database.EnsureCreatedAsync();
        using var db = Open(scope.ServiceProvider);
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Add(new Item { Name = "discard" });
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }
        db.ChangeTracker.Clear();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Add(new Item { Name = "commit" });
            await db.SaveChangesAsync();
            Assert.False(await logs.AuditRecords.AnyAsync());
            await tx.CommitAsync();
        }
        db.ChangeTracker.Clear();
        db.Add(new Item { Id = 1, Name = "duplicate" });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();
        db.Add(new Item { Name = "cancel" });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.SaveChangesAsync(new CancellationToken(true)));
        db.ChangeTracker.Clear();
        db.Add(new Item { Name = "next" });
        await db.SaveChangesAsync();
        var records = await logs.AuditRecords.ToListAsync();
        Assert.Equal(2, records.Count);
        Assert.Contains(records, r => r.NewValue!.Contains("commit"));
        Assert.Contains(records, r => r.NewValue!.Contains("next"));
    }

    [Fact]
    public void NonRelationalAndCustomStores_CanStart()
    {
        using var custom = Host(x => x.WithStore(new Capture()));
        using var file = Host(x => x.WithStore<AuditFileStore>());
        using var memory = Host(x => x.WithAuditRecordsDbContextStore(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString())),
            DatabaseType.InMemory);
        foreach (var host in new[] { custom, file, memory })
        {
            using var scope = host.CreateScope();
            foreach (var startup in host.GetServices<IStartupFilter>()) startup.Configure(_ => { })(null!);
            Assert.Single(scope.ServiceProvider.GetServices<IAuditStore>());
        }

        using var memoryScope = memory.CreateScope();
        using var db = Open(memoryScope.ServiceProvider);
        db.Add(new Item { Name = "stored" });
        db.SaveChanges();
        var logs = memoryScope.ServiceProvider.GetRequiredService<AuditRecordsDbContext>();
        Assert.Contains("stored", logs.AuditRecords.Single().NewValue);
    }

    [Fact]
    public async Task Factory_UsesOperationScopes_WithScopeValidation()
    {
        var store = new Capture();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContextFactory<App>((sp, options) =>
            options.UseSqlite("Data Source=:memory:").AddAuditInterceptor(sp));
        services.AddScoped<IUserIdProvider, Actor>();
        services.AddEFCoreAutoAudit(c => c.WithStore(store), DatabaseType.Sqlite);
        await using var host = services.BuildServiceProvider(true);
        var factory = host.GetRequiredService<IDbContextFactory<App>>();
        foreach (var name in new[] { "one", "two" })
        {
            await using var db = await factory.CreateDbContextAsync();
            await db.Database.OpenConnectionAsync();
            await db.Database.EnsureCreatedAsync();
            db.Add(new Item { Name = name });
            await db.SaveChangesAsync();
        }
        Assert.Equal(2, store.Users.Distinct().Count());
    }

    private sealed class Capture : IAuditStore
    {
        public List<string?> Names { get; } = new();
        public List<string?> Users { get; } = new();

        public Task SaveAsync(ICollection<AuditEntryDto> entries)
        {
            foreach (var entry in entries)
            {
                Names.Add(entry.NewValues?.GetValueOrDefault("Name")?.ToString());
                Users.Add(entry.UpdatedBy);
            }
            return Task.CompletedTask;
        }
    }

    private sealed class Actor : IUserIdProvider
    {
        private readonly string _id = Guid.NewGuid().ToString();
        public string GetUserId() => _id;
    }

    private sealed class Pause : SaveChangesInterceptor
    {
        internal TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,
            InterceptionResult<int> result, CancellationToken token = default)
        {
            Ready.SetResult();
            await Resume.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return result;
        }
    }

    private sealed class App(DbContextOptions<App> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder b)
        {
            b.Entity<Item>().Property(x => x.Password).HasColumnName("renamed");
            b.Entity<Item>().Property(x => x.OtherValue).HasColumnName("access_token");
            b.Entity<OnlyKey>();
            b.Entity<Other>();
        }
    }

    private sealed class Item
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Password { get; set; } = "";
        public string OtherValue { get; set; } = "";
    }

    private sealed class OnlyKey { public int Id { get; set; } }
    private sealed class Other { public int Id { get; set; } public string Name { get; set; } = ""; }
}
