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

    [Fact]
    public async Task Login_PreservesDisplayOptionsAndAuthorizesPageAssetsAndApi()
    {
        using var server = CreateServer();
        using var client = server.CreateClient();
        var service = server.Services.GetRequiredService<IDevLogDashboardTicketService>();
        var url = service.CreateLoginUrl();
        url.Should().StartWith("/tools/logs/?ticket=");
        var response = await client.GetAsync("/portal" + url + "&embed=true&showLogo=false&headerColor=1677ff");
        response.StatusCode.Should().Be(HttpStatusCode.Found);
        response.Headers.Location!.OriginalString.Should().Be("/portal/tools/logs/?embed=true&showLogo=false&headerColor=1677ff");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        response.Headers.GetValues("Referrer-Policy").Single().Should().Be("no-referrer");
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        cookie.Should().Contain("path=/portal/tools/logs").And.Contain("max-age=7200")
            .And.Contain("secure").And.Contain("httponly").And.Contain("samesite=none");

        foreach (var path in new[] { "/", "/styles.css", "/app.js", "/api/serverTime" })
        {
            var target = "/portal/tools/logs" + path;
            (await client.GetAsync(target)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            using var request = new HttpRequestMessage(HttpMethod.Get, target);
            request.Headers.Add("Cookie", cookie.Split(';')[0]);
            (await client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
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
        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Found);
        responses[0].Headers.Location!.OriginalString.Should().Be("/tools/logs/");
        using var first = issuer.CreateClient();
        first.DefaultRequestHeaders.Add("Cookie", responses[0].Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        (await first.GetAsync("/tools/logs/")).StatusCode.Should().Be(HttpStatusCode.OK);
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
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=');
        client.DefaultRequestHeaders.Add("Cookie", cookie[0] + "=" + ticket);
        (await client.GetAsync("/tools/logs/")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("test:sample")));
        (await client.GetAsync("/tools/logs/")).StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var value in new[] { "", "bad!", ticket + "&Ticket=" + ticket, cookie[1], ticket.Insert(15, "a") })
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
            client.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        }
        await Task.Delay(30);
        (await client.GetAsync(expireTicket ? url : "/tools/logs/")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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
