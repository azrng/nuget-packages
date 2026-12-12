using Azrng.EFCore.Entities;
using Azrng.EFCore.MySQL;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Common.EFCore.MySQL.Test;

public class ModelTests
{
    [Fact]
    public void BaseContext_CanBuildModelWithoutOpeningConnection()
    {
        var options = new DbContextOptionsBuilder<CustomContext>()
            .UseMySql("Database=unused", new MySqlServerVersion(new Version(8, 0, 30))).Options;
        using var context = new CustomContext(options);
        Assert.Contains("sample_row", context.Set<Row>().ToQueryString());
    }

    private sealed class CustomContext : BaseDbContext
    {
        public CustomContext(DbContextOptions<CustomContext> options) : base(options) { }
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Row>().ToTable("sample_row");
    }

    private sealed class Row : IdentityBaseEntity<int> { }
}
