using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Azrng.DevLogDashboard.Authentication;
using Azrng.DevLogDashboard.Extensions;
using Azrng.DevLogDashboard.Options;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DevLogDashboard.Test.Middleware;

public class TicketAuthenticationTests
{
    private static TestServer CreateServer(Action<DevLogDashboardOptions>? configure = null,
        IDataProtectionProvider? provider = null)
    {
        return new TestServer(new WebHostBuilder()
            .ConfigureServices(services =>
            {
                services.AddSingleton<IDataProtectionProvider>(provider ?? new EphemeralDataProtectionProvider());
                services.AddDevLogDashboard(options =>
                {
                    options.EndpointPath = "/tools/logs";
                    options.TicketAuthentication = new();
                    configure?.Invoke(options);
                });
            })
            .Configure(app =>
            {
                app.UsePathBase("/portal");
                app.UseDevLogDashboard();
            }))
        {
            BaseAddress = new Uri("https://localhost")
        };
    }

    private static async Task<string> ReadToken(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Headers.GetValues("Referrer-Policy").Single().Should().Be("no-referrer");
        var html = await response.Content.ReadAsStringAsync();
        const string marker = "name=\"dashboard-session\" content=\"";
        html.Should().Contain(marker);
        return html.Split(marker)[1].Split('"')[0];
    }

    [Fact]
    public async Task Login_ProvidesSessionAndReloadOnlyProvidesShell()
    {
        using var server = CreateServer();
        using var client = server.CreateClient();
        var url = server.Services.GetRequiredService<IDevLogDashboardTicketService>().CreateLoginUrl();
        url.Should().StartWith("/tools/logs/?ticket=");
        var login = await client.GetAsync("/portal" + url + "&embed=true");
        var token = await ReadToken(login);
        token.Should().NotBeNullOrEmpty();
        (await ReadToken(await client.GetAsync("/portal/tools/logs/?resume=1"))).Should().BeEmpty();
        foreach (var path in new[] { "/styles.css", "/app.js" })
        {
            (await client.GetAsync("/portal/tools/logs" + path)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        foreach (var path in new[] { "/", "/api/serverTime?resume=1", "/api/logs", "/api/traces" })
        {
            (await client.GetAsync("/portal/tools/logs" + path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await client.GetAsync("/portal/tools/logs/api/serverTime")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("http://localhost/tools/logs/api/serverTime")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SharedKeys_AllowConcurrentLoginsAndSessionAcrossInstances()
    {
        var keys = new EphemeralDataProtectionProvider();
        using var issuer = CreateServer(provider: keys);
        using var other = CreateServer(provider: keys);
        using var client = other.CreateClient();
        var ticket = issuer.Services.GetRequiredService<IDevLogDashboardTicketService>().CreateTicket();
        var responses = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => client.GetAsync("/tools/logs?ticket=" + ticket)));
        var tokens = await Task.WhenAll(responses.Select(ReadToken));
        tokens.Should().OnlyHaveUniqueItems();
        (await responses[0].Content.ReadAsStringAsync()).Should().Contain("<base href=\"/tools/logs/\">");
        using var first = issuer.CreateClient();
        first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens[0]);
        (await first.GetAsync("/tools/logs/api/serverTime")).StatusCode.Should().Be(HttpStatusCode.OK);
        using var isolated = CreateServer();
        using var isolatedClient = isolated.CreateClient();
        (await isolatedClient.GetAsync("/tools/logs/?ticket=" + ticket)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TicketAndSession_AreNotInterchangeableAndInvalidTicketCannotFallBack()
    {
        using var server = CreateServer(o => o.BasicAuthentication = new() { UserName = "test", Password = "sample" });
        using var client = server.CreateClient();
        var ticket = server.Services.GetRequiredService<IDevLogDashboardTicketService>().CreateTicket();
        var login = await client.GetAsync("/tools/logs/?ticket=" + ticket);
        var token = await ReadToken(login);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ticket);
        (await client.GetAsync("/tools/logs/api/serverTime")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("test:sample")));
        (await client.GetAsync("/tools/logs/")).StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var value in new[] { "", "bad!", ticket + "&Ticket=" + ticket, token, ticket.Insert(15, "a") })
        {
            var rejected = await client.GetAsync("/tools/logs/?ticket=" + value);
            rejected.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            rejected.Headers.Contains("Set-Cookie").Should().BeFalse();
            rejected.Headers.WwwAuthenticate.Should().BeEmpty();
        }
        (await client.GetAsync("http://localhost/tools/logs/?ticket=" + ticket)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Expiration_IsEnforcedByServer(bool expireTicket)
    {
        using var server = CreateServer(o => o.TicketAuthentication = new()
        {
            TicketLifetime = expireTicket ? TimeSpan.FromTicks(1) : TimeSpan.FromMinutes(1),
            SessionLifetime = TimeSpan.FromTicks(1)
        });
        using var client = server.CreateClient();
        var url = server.Services.GetRequiredService<IDevLogDashboardTicketService>().CreateLoginUrl();
        if (!expireTicket)
        {
            var login = await client.GetAsync(url);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ReadToken(login));
        }
        await Task.Delay(30);
        (await client.GetAsync(expireTicket ? url : "/tools/logs/api/serverTime")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void Registration_RequiresOptInAndPositiveLifetimes()
    {
        using var services = new ServiceCollection().AddDevLogDashboard().BuildServiceProvider();
        services.GetService<IDevLogDashboardTicketService>().Should().BeNull();
        foreach (var options in new[]
        {
            new DevLogDashboardTicketAuthenticationOptions { TicketLifetime = TimeSpan.Zero },
            new DevLogDashboardTicketAuthenticationOptions { SessionLifetime = TimeSpan.FromMinutes(-1) }
        })
        {
            Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddDevLogDashboard(o => o.TicketAuthentication = options));
        }
    }
}
