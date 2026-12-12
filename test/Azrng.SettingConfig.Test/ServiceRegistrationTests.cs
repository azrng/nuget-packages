using System.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Azrng.SettingConfig.Dto;
using Azrng.SettingConfig.Interface;
using Azrng.SettingConfig.Service;
using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Azrng.SettingConfig.Test;

public class ServiceRegistrationTests
{
    [Fact]
    public void AddSettingConfig_ShouldRegisterExpectedServicesAndApplyOptions()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddSettingConfig<TestConnectInterface>(options =>
        {
            options.DbConnectionString = "Host=localhost;Username=test;Password=test;Database=setting_test";
            options.RoutePrefix = "systemSetting";
            options.ApiRoutePrefix = "/api/custom-setting/";
            options.PageTitle = "Custom Title";
            options.PageDescription = "Custom Description";
        });

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var options = provider.GetRequiredService<IOptions<DashboardOptions>>().Value;
        var dbConnection = scope.ServiceProvider.GetRequiredService<IDbConnection>();
        var connectInterface = scope.ServiceProvider.GetRequiredService<IConnectInterface>();
        var dataSourceProvider = scope.ServiceProvider.GetRequiredService<IDataSourceProvider>();
        var configSettingService = scope.ServiceProvider.GetRequiredService<IConfigSettingService>();
        var externalProvideService = scope.ServiceProvider.GetRequiredService<IConfigExternalProvideService>();
        var distributedCache = provider.GetRequiredService<IDistributedCache>();

        options.ApiRoutePrefix.Should().Be("/api/custom-setting/");
        options.PageTitle.Should().Be("Custom Title");
        dbConnection.Should().BeOfType<NpgsqlConnection>();
        connectInterface.Should().BeOfType<TestConnectInterface>();
        dataSourceProvider.GetType().Name.Should().Be("PgsqlDataSourceProvider");
        configSettingService.GetType().Name.Should().Be("ConfigSettingService");
        externalProvideService.GetType().Name.Should().Be("ConfigExternalProvideService");
        distributedCache.Should().NotBeNull();
    }

    [Fact]
    public async Task DefaultConnectInterface_ShouldReturnSuccessfulCallbacks()
    {
        var connectInterface = new DefaultConnectInterface();
        var request = new UpdateConfigDetailsRequest
        {
            ConfigId = 1,
            Description = "desc",
            Value = "value"
        };

        var validate = await connectInterface.ItemValidate(request);
        var edit = await connectInterface.EditSuccessHandle("key", "value");
        var delete = await connectInterface.DeleteSuccessHandle("key", "value");

        validate.Should().Be((true, string.Empty));
        edit.Should().Be((true, string.Empty));
        delete.Should().Be((true, string.Empty));
    }

    [Fact]
    public async Task SeparateHostsUseTheirOwnRoutesAndConfigureOnce()
    {
        var calls = 0;
        WebApplication CreateHost(string route)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            builder.Services.AddSettingConfig(options =>
            {
                calls++;
                options.DbConnectionString = "Host=unused";
                options.ApiRoutePrefix = route;
            });
            builder.Services.AddSingleton<IDataSourceProvider>(new FakeDataSourceProvider());
            return builder.Build();
        }

        await using var first = CreateHost("/api/first/");
        await using var second = CreateHost("/api/second");
        foreach (var app in new[] { first, second })
        {
            app.UseSettingDashboard();
            app.MapControllers();
            await app.StartAsync();
            var prefix = app.Services.GetRequiredService<IOptions<DashboardOptions>>().Value.ApiRoutePrefix.Trim('/');
            var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>();
            routes.Should().HaveCount(6);
            foreach (var endpoint in routes)
                endpoint.RoutePattern.RawText.Should().StartWith(prefix + "/");

            // TestServer 未设置远程地址，默认本地策略应拒绝页面和 API。
            using var client = app.GetTestClient();
            (await client.GetAsync("/systemSetting/index.html")).StatusCode.Should().Be(System.Net.HttpStatusCode.Unauthorized);
            (await client.GetAsync("/" + prefix + "/page")).StatusCode.Should().Be(System.Net.HttpStatusCode.Unauthorized);
        }
        calls.Should().Be(2);
    }
}
