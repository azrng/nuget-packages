using Azrng.DevLogDashboard.Background;
using Azrng.DevLogDashboard.Extensions;
using Azrng.DevLogDashboard.Models;
using Azrng.DevLogDashboard.Options;
using Azrng.DevLogDashboard.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Azrng.DevLogDashboard.Test.Options;

public class DevLogDashboardOptionsTests
{
    [Fact]
    public void GenericRegistration_ShouldSupportDefaultsAndNamedBackgroundOptions()
    {
        using var defaults = new ServiceCollection()
            .AddDevLogDashboard<InMemoryLogStore>()
            .BuildServiceProvider();
        using var configured = new ServiceCollection()
            .AddDevLogDashboard<InMemoryLogStore>(configureBackgroundOptions: options => options.BatchSize = 7)
            .BuildServiceProvider();

        defaults.GetRequiredService<ILogStore>().Should().BeOfType<InMemoryLogStore>();
        configured.GetRequiredService<BackgroundLogWriterOptions>().BatchSize.Should().Be(7);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InMemoryRegistration_ShouldApplyCapacityWithOrWithoutBackgroundOptions(bool generic)
    {
        var services = new ServiceCollection();
        if (generic)
        {
            services.AddDevLogDashboard<InMemoryLogStore>(o => o.MaxLogCount = 2, b => b.BatchSize = 1);
        }
        else
        {
            services.AddDevLogDashboard(o => o.MaxLogCount = 2);
        }

        using var provider = services.BuildServiceProvider();
        var store = provider.GetRequiredService<ILogStore>();
        await store.AddBatchAsync([new LogEntry { Id = "1" }, new LogEntry { Id = "2" }, new LogEntry { Id = "3" }]);

        var page = await store.QueryAsync(new LogQuery());
        page.Items.Select(x => x.Id).Should().BeEquivalentTo("2", "3");
    }

    [Fact]
    public void DefaultValues_ShouldBeCorrect()
    {
        var options = new DevLogDashboardOptions();

        options.EndpointPath.Should().Be("/dev-logs");
        options.MaxLogCount.Should().Be(10000);
        options.OnlyLogErrors.Should().BeFalse();
        options.MinLogLevel.Should().Be(LogLevel.Trace);
        options.BasicAuthentication.Should().BeNull();
        options.ApplicationName.Should().BeNull();
        options.ApplicationVersion.Should().BeNull();
        options.MaxPropertySerializationLength.Should().Be(2048);
        options.SkipStructuredProperties.Should().BeFalse();
    }

    [Fact]
    public void IgnoredPaths_ShouldContainDefaults()
    {
        var options = new DevLogDashboardOptions();

        options.IgnoredPaths.Should().Contain("/health");
        options.IgnoredPaths.Should().Contain("/healthz");
        options.IgnoredPaths.Should().Contain("/ready");
        options.IgnoredPaths.Should().Contain("/metrics");
        options.IgnoredPaths.Should().Contain("/dev-logs");
        options.IgnoredPaths.Should().Contain("/favicon.ico");
        options.IgnoredPaths.Should().HaveCount(6);
    }

    [Fact]
    public void Properties_CanBeSetAndRetrieved()
    {
        var authOptions = new DevLogDashboardBasicAuthenticationOptions();
        var options = new DevLogDashboardOptions
        {
            EndpointPath = "/custom-path",
            MaxLogCount = 5000,
            OnlyLogErrors = true,
            MinLogLevel = LogLevel.Error,
            BasicAuthentication = authOptions,
            ApplicationName = "MyApp",
            ApplicationVersion = "2.0.0",
            MaxPropertySerializationLength = 4096,
            SkipStructuredProperties = true
        };

        options.EndpointPath.Should().Be("/custom-path");
        options.MaxLogCount.Should().Be(5000);
        options.OnlyLogErrors.Should().BeTrue();
        options.MinLogLevel.Should().Be(LogLevel.Error);
        options.BasicAuthentication.Should().BeSameAs(authOptions);
        options.ApplicationName.Should().Be("MyApp");
        options.ApplicationVersion.Should().Be("2.0.0");
        options.MaxPropertySerializationLength.Should().Be(4096);
        options.SkipStructuredProperties.Should().BeTrue();
    }

    [Fact]
    public void IgnoredPaths_CanBeCustomized()
    {
        var options = new DevLogDashboardOptions();
        options.IgnoredPaths = new List<string> { "/custom-health" };

        options.IgnoredPaths.Should().HaveCount(1);
        options.IgnoredPaths.Should().Contain("/custom-health");
    }
}
