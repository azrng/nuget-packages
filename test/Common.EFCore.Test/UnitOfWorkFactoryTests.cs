using Azrng.EFCore;
using Azrng.EFCore.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Common.EFCore.Test;

public class UnitOfWorkFactoryTests
{
    [Fact]
    public async Task ParallelOperations_HaveIndependentContextsAndOwnTheirLifetime()
    {
        var services = new ServiceCollection();
        services.AddDbContextFactory<OperationContext>(options => options.UseSqlite("Data Source=:memory:"));
        services.AddUnitOfWork<OperationContext>().AddBlazorUnitOfWork<OperationContext>()
                .AddBlazorUnitOfWork<OperationContext>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var factory = Assert.Single(scope.ServiceProvider.GetServices<IUnitOfWorkFactory<OperationContext>>());
        var scoped = scope.ServiceProvider.GetRequiredService<IUnitOfWork<OperationContext>>();
        Assert.Same(scoped, scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        await using var first = await factory.CreateAsync();
        await using var second = await factory.CreateAsync();
        Assert.NotSame(first.DbContext, second.DbContext);
        Assert.NotSame(first.DbContext, scoped.DbContext);
        Assert.Same(first.GetRepository<Row>(), first.GetRepository<Row>());
        await Task.WhenAll(InsertAsync(first, 11), InsertAsync(second, 22));
        await first.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => first.DbContext.Set<Row>());
        Assert.Equal(22, (await second.GetRepository<Row>().Entities.SingleAsync()).Id);
        Assert.NotNull(scoped.DbContext.Set<Row>());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => factory.CreateAsync(new CancellationToken(true)));
    }

    private static async Task InsertAsync(UnitOfWork<OperationContext> work, int id)
    {
        await work.DbContext.Database.OpenConnectionAsync();
        await work.DbContext.Database.EnsureCreatedAsync();
        await using var tx = await work.BeginTransactionScopeAsync();
        await work.GetRepository<Row>().AddAsync(new Row { Id = id });
        Assert.Equal(1, await work.SaveChangesAsync());
        await tx.CommitAsync();
    }

    [Fact]
    public void MissingContextFactory_FailsAtRegistration()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddBlazorUnitOfWork<OperationContext>());
    }

    private sealed class OperationContext : DbContext
    {
        public OperationContext(DbContextOptions<OperationContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Row>();
    }

    private sealed class Row : IdentityBaseEntity<int> { }
}
