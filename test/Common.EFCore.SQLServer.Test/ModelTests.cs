using Azrng.EFCore;
using Azrng.EFCore.Entities;
using Azrng.EFCore.SQLServer;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Common.EFCore.SQLServer.Test;

public class ModelTests
{
    [Fact]
    public async Task BaseContext_DiscoversGenericAndAuditEntities_AndAppliesConfiguration()
    {
        var services = new ServiceCollection();
        services.AddEntityFrameworkFactory<BaseDbContext>(o => o.ConnectionString = "Server=localhost;Database=unused")
                .AddBlazorUnitOfWork<BaseDbContext>();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<IUnitOfWorkFactory<BaseDbContext>>();
        await using var work = await factory.CreateAsync();
        Assert.Contains("[custom_table]", work.GetRepository<AuditRow>().Entities.ToQueryString());
        Assert.NotNull(work.DbContext.Model.FindEntityType(typeof(GenericRow)));
    }

    public sealed class GenericRow : IdentityBaseEntity<Guid> { }
    public sealed class AuditRow : IdentityOperatorStatusEntity { }
    public sealed class RowMapping : IEntityTypeConfiguration<AuditRow>
    {
        public void Configure(EntityTypeBuilder<AuditRow> builder) => builder.ToTable("custom_table");
    }
}
