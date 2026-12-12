using Azrng.Dapper.Repository;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.Dapper.Test;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddDapper_MultipleCalls_KeepFirstRegistration()
    {
        var services = new ServiceCollection();
        services.AddDapper(options => options.DefaultCommandTimeout = 15);
        services.AddDapper();

        Assert.Single(services, service => service.ServiceType == typeof(IDapperRepository));
        using var provider = services.BuildServiceProvider();
        var options = Assert.Single(provider.GetServices<DapperRepositoryOptions>());
        Assert.Equal(15, options.DefaultCommandTimeout);
    }
}
