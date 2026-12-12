using Azrng.EFCore;
using Azrng.EFCore.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Common.EFCore.InMemory.Test;

public class RepositoryTests
{
    [Fact]
    public async Task BatchOperations_SaveOnlyMatchedRows()
    {
        var services = new ServiceCollection();
        services.AddEntityFrameworkFactory<MemoryContext>(Guid.NewGuid().ToString()).AddBlazorUnitOfWork<MemoryContext>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IUnitOfWorkFactory<MemoryContext>>();
        await using var work = await factory.CreateAsync();
        var repository = work.GetRepository<Row>();
        var first = new Row { Id = 1, Name = "原值", Count = 8 };
        var second = new Row { Id = 2, Name = "其他" };
        await repository.AddAsync(new[] { first, second }, true);
        second.Name = "仅本地";
        await repository.AddAsync(new Row { Id = 3, Name = "挂起" });
#if NET7_0_OR_GREATER
        var name = "新值";
        Assert.Equal(1, await repository.UpdateAsync(x => x.Id == 1,
            s => s.SetProperty(x => x.Name, name).SetProperty(x => x.Count, x => x.Count + 1)));
        var row = await repository.GetByIdAsync(1);
        Assert.Equal(name, row.Name);
        Assert.Equal(9, row.Count);
#endif
        Assert.Equal(1, await repository.DeleteAsync(x => x.Id == 1));
        Assert.Null(await repository.GetByIdAsync(1));
        await using var other = await factory.CreateAsync();
        var remaining = await other.GetRepository<Row>().Entities.SingleAsync();
        Assert.Equal("其他", remaining.Name);
        Assert.Equal(2, await work.SaveChangesAsync());
    }

    private sealed class MemoryContext : DbContext
    {
        public MemoryContext(DbContextOptions<MemoryContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Row>();
    }

    private sealed class Row : IdentityBaseEntity<int>
    {
        public string Name { get; set; } = string.Empty;
        public int Count { get; set; }
    }
}
