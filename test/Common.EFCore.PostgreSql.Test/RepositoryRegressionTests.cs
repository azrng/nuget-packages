using Azrng.Core.Requests;
using Azrng.EFCore;
using Azrng.EFCore.Entities;
using Azrng.EFCore.EntityTypeConfigurations;
using Azrng.EFCore.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Data;

namespace Common.EFCore.PostgreSql.Test;

public class RepositoryRegressionTests
{
    [Fact]
    public void ModelSettings_AreIsolated_AcrossContextsAndProviders()
    {
        var services = new ServiceCollection();
        services.AddEntityFramework<FirstContext>(o =>
        {
            o.ConnectionString = "Host=localhost;Database=unused";
            o.Schema = "ledger_a";
            o.UseOldUpdateColumn = true;
        });
        services.AddEntityFrameworkFactory<SecondContext>(o =>
        {
            o.ConnectionString = "Host=localhost;Database=unused";
            o.Schema = "ledger_b";
        });
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var first = scope.ServiceProvider.GetRequiredService<FirstContext>().Set<AuditRow>().ToQueryString();
        var second = scope.ServiceProvider.GetRequiredService<SecondContext>().Set<AuditRow>().ToQueryString();
        Assert.Contains("ledger_a.auditrow", first);
        Assert.Contains("modify_time", first);
        Assert.Contains("ledger_b.auditrow", second);
        Assert.DoesNotContain("modify_time", second);

        var other = new ServiceCollection();
        other.AddEntityFramework<FirstContext>(o => o.ConnectionString = "Host=localhost;Database=unused");
        using var otherProvider = other.BuildServiceProvider();
        using var otherScope = otherProvider.CreateScope();
        var sql = otherScope.ServiceProvider.GetRequiredService<FirstContext>().Set<AuditRow>().ToQueryString();
        Assert.DoesNotContain("ledger_", sql);
        Assert.DoesNotContain("modify_time", sql);
    }

    [Fact]
    public async Task InvalidParameter_DoesNotOpenConnection()
    {
        var services = new ServiceCollection();
        services.AddEntityFramework<TestDbContext>(o => o.ConnectionString = "Host=localhost;Database=unused");
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await Assert.ThrowsAsync<ArgumentException>(() => work.ExecuteScalarAsync("select @p", 42));
        Assert.Throws<ArgumentException>(() => work.ExecuteScalar("select @p", new object[] { null! }));
        Assert.Equal(ConnectionState.Closed, work.GetDatabase().GetDbConnection().State);
    }

    [PostgresFact]
    public async Task AllRepositoryPaths_DeleteOnlyMatchingRows_AndInvalidateCleanEntries()
    {
        var services = new ServiceCollection();
        services.AddEntityFramework<TestDbContext>(o => o.ConnectionString = PostgresFactAttribute.Connection);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var work = sp.GetRequiredService<IUnitOfWork>();
        var db = sp.GetRequiredService<TestDbContext>();
        await using var transaction = await work.BeginTransactionScopeAsync();
        foreach (var repository in new[]
                 {
                     sp.GetRequiredService<IBaseRepository<TestEntity>>(),
                     sp.GetRequiredService<IBaseRepository<TestEntity, TestDbContext>>(),
                     work.GetRepository<TestEntity>(),
                     RepositoryFactory.GenerateRepository<TestEntity>(db)
                 })
        {
            var target = new TestEntity("删除", "原值");
            var untouched = new TestEntity("其他", "未修改");
            await repository.AddAsync(new[] { target, untouched }, true);
            untouched.Name = "暂不提交";
            var pending = new TestEntity("挂起", "不应提交");
            await repository.AddAsync(pending);
#if NET7_0_OR_GREATER
            Assert.Equal(1, await repository.UpdateAsync(x => x.Id == target.Id, s => s.SetProperty(x => x.Name, "新值")));
            Assert.Equal("新值", (await repository.GetByIdAsync(target.Id)).Name);
#endif
            Assert.Equal(1, await repository.DeleteAsync(x => x.Id == target.Id));
            Assert.Null(await repository.GetByIdAsync(target.Id));
            Assert.False(await repository.AnyAsync(x => x.Id == pending.Id));
            Assert.Equal("未修改", (await repository.GetAsync(x => x.Id == untouched.Id)).Name);
            Assert.Equal(EntityState.Modified, db.Entry(untouched).State);
            Assert.Equal(EntityState.Added, db.Entry(pending).State);
            db.ChangeTracker.Clear();
        }
    }

    [PostgresFact]
    public async Task Pagination_UsesRequestedOrdering_AndEmptyUpdateIsNoOp()
    {
        var services = new ServiceCollection();
        services.AddEntityFramework<TestDbContext>(o => o.ConnectionString = PostgresFactAttribute.Connection);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var rep = scope.ServiceProvider.GetRequiredService<IBaseRepository<TestEntity>>();
        var query = rep.EntitiesNoTacking.Where(x => x.Id == 1 || x.Id == 2);
        var request = new GetPageSortRequest(1, 1, [new SortContent(nameof(TestEntity.Id), SortEnum.Desc)]);
        var page = await rep.GetPageListAsync(query, request);
        Assert.Equal(2, Assert.Single(page.Rows).Id);
        Assert.Equal(2, page.PageInfo.Total);
#if NET10_0_OR_GREATER
        var calls = 0;
        Assert.Equal(0, await rep.UpdateAsync(x => x.Id == 1, setters =>
        {
            calls++;
            setters.SetPropertyIfNotNullOrWhiteSpace(x => x.Name!, "  ");
        }));
        Assert.Equal(1, calls);
#endif
    }

    [PostgresFact]
    public async Task BlazorFactory_ConcurrentOperations_UseDifferentSessions()
    {
        var services = new ServiceCollection();
        services.AddEntityFrameworkFactory<TestDbContext>(o => o.ConnectionString = PostgresFactAttribute.Connection)
                .AddBlazorUnitOfWork<TestDbContext>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IUnitOfWorkFactory<TestDbContext>>();
        await using var first = await factory.CreateAsync();
        await using var second = await factory.CreateAsync();
        await using var tx = await first.BeginTransactionScopeAsync();
        var entity = new TestEntity(Guid.NewGuid().ToString(), "事务内写入");
        await first.GetRepository<TestEntity>().AddAsync(entity, true);
        var sessions = await Task.WhenAll(first.ExecuteScalarAsync("select pg_backend_pid()"),
                                          second.ExecuteScalarAsync("select pg_backend_pid()"));
        Assert.NotEqual(sessions[0], sessions[1]);
        Assert.Equal(1L, await first.ExecuteScalarAsync("select count(*) from test_table where id=@id",
            new Npgsql.NpgsqlParameter("id", entity.Id)));
        Assert.False(await second.GetRepository<TestEntity>().AnyAsync(x => x.Id == entity.Id));
        await tx.RollbackAsync();
        Assert.False(await second.GetRepository<TestEntity>().AnyAsync(x => x.Id == entity.Id));
    }

    private sealed class AuditRow : IdentityOperatorStatusEntity { }

    private sealed class FirstContext(DbContextOptions<FirstContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new EntityTypeConfigurationIdentityOperatorStatus<AuditRow>());
    }

    private sealed class SecondContext(DbContextOptions<SecondContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new EntityTypeConfigurationIdentityOperatorStatus<AuditRow>());
    }
}
