using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text;
using Azrng.SettingConfig.Service;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Azrng.SettingConfig.BasicAuthorization.Test;

public class DashboardIntegrationTests
{
    [Fact]
    public async Task DashboardAndAllControllerActionsShareBasicPolicy()
    {
        var store = new Mock<IDataSourceProvider>();
        store.Setup(x => x.InitAsync()).ReturnsAsync(true);
        store.Setup(x => x.GetConfigKeyAsync(1)).ReturnsAsync("k");
        store.Setup(x => x.UpdateConfigVersionAsync(1, "v", "desc", "test")).ReturnsAsync(true);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSettingConfig(o =>
        {
            o.DbConnectionString = "Host=unused";
            o.ApiRoutePrefix = "/api/custom/";
            o.Authorization = [new BasicAuthAuthorizationFilter(new BasicAuthAuthorizationFilterOptions
            {
                Users = [new BasicAuthAuthorizationUser { Login = "test", PasswordClear = "sample" }]
            })];
        });
        builder.Services.AddSingleton(store.Object);
        await using var app = builder.Build();
        app.UseSettingDashboard();
        app.MapControllers();
        app.MapGet("/other", () => "ok");
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://localhost");
        var redirect = await client.GetAsync("http://localhost/systemSetting/index.html");
        Assert.Equal(HttpStatusCode.MovedPermanently, redirect.StatusCode);
        Assert.Equal("https", redirect.Headers.Location?.Scheme);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/other")).StatusCode);
        foreach (var (method, path) in new[]
        {
            ("GET", "/systemSetting/index.html"), ("GET", "/api/custom/page"),
            ("GET", "/api/custom/1/details"), ("GET", "/api/custom/history/list/k"),
            ("PUT", "/api/custom/details"), ("DELETE", "/api/custom/1"), ("PUT", "/api/custom/restore/1")
        })
        {
            using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("Basic", Assert.Single(response.Headers.WwwAuthenticate).Scheme);
        }
        Assert.Single(store.Invocations);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("test:sample")));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/systemSetting/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/custom/page")).StatusCode);
        var edit = await client.PutAsJsonAsync("/api/custom/details", new { configId = 1, value = "v", description = "desc" });
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        store.Verify(x => x.UpdateConfigVersionAsync(1, "v", "desc", "test"), Times.Once);
    }
}
