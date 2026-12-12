using Azrng.EFCore;
using Azrng.EFCore.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using System.Data.Common;
using Xunit;

namespace Common.EFCore.SQLite.Test;

public class RepositoryTests
{
#if NET7_0_OR_GREATER
    [Fact]
    public async Task BatchCommands_GoDirectlyToSql_WithoutReadingRows()
    {
        var commands = new CommandLog();
        var services = new ServiceCollection();
        services.AddEntityFramework<CustomContext>(o => o.ConnectionString = "Data Source=:memory:",
            dbContextOptionBuild: (_, options) => options.AddInterceptors(commands));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var work = scope.ServiceProvider.GetRequiredService<IUnitOfWork<CustomContext>>();
        await work.DbContext.Database.OpenConnectionAsync();
        await work.DbContext.Database.EnsureCreatedAsync();
        var repo = work.GetRepository<Row>();
        await repo.AddAsync(new Row { Id = 1 }, true);
        commands.Sql.Clear();
        Assert.Equal(1, await repo.UpdateAsync(x => x.Id == 1, s => s.SetProperty(x => x.Value, 123)));
        Assert.Equal(1, await repo.DeleteAsync(x => x.Value == 123));
        Assert.Collection(commands.Sql,
            update => Assert.StartsWith("UPDATE", update),
            delete => Assert.StartsWith("DELETE", delete));
    }

    private sealed class CommandLog : DbCommandInterceptor
    {
        internal List<string> Sql { get; } = new();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
#endif

    [Fact]
    public async Task CustomContext_ExecutesBatchAndSqlInSameTransaction()
    {
        var services = new ServiceCollection();
        services.AddEntityFrameworkFactory<CustomContext>(o => o.ConnectionString = "Data Source=:memory:")
                .AddBlazorUnitOfWork<CustomContext>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IUnitOfWorkFactory<CustomContext>>();
        await using var work = await factory.CreateAsync();
        await work.DbContext.Database.OpenConnectionAsync();
        await work.DbContext.Database.EnsureCreatedAsync();
        var repo = work.GetRepository<Row>();
        await repo.AddAsync(new Row { Id = 1 }, true);
        await repo.AddAsync(new Row { Id = 2 });
        await using (var tx = await work.BeginTransactionScopeAsync())
        {
            Assert.Equal(1, await repo.DeleteAsync(x => x.Id == 1));
            Assert.Equal(0L, await work.ExecuteScalarAsync("SELECT COUNT(*) FROM items"));
            await tx.RollbackAsync();
        }
        Assert.True(await repo.AnyAsync(x => x.Id == 1));
        Assert.False(await repo.AnyAsync(x => x.Id == 2));
        Assert.Equal(1, await work.SaveChangesAsync());
    }

    private sealed class CustomContext : DbContext
    {
        public CustomContext(DbContextOptions<CustomContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Row>().ToTable("items");
    }

    private sealed class Row : IdentityBaseEntity<int>
    {
        public int Value { get; set; }
    }
}
