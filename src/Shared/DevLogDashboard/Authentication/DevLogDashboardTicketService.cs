using System.Security.Cryptography;
using Azrng.DevLogDashboard.Options;
using Microsoft.AspNetCore.DataProtection;

namespace Azrng.DevLogDashboard.Authentication;

internal sealed class DevLogDashboardTicketService : IDevLogDashboardTicketService
{
    private readonly ITimeLimitedDataProtector _ticket;
    private readonly ITimeLimitedDataProtector _session;
    private readonly string _endpoint;
    private readonly DevLogDashboardTicketAuthenticationOptions _options;

    public DevLogDashboardTicketService(IDataProtectionProvider provider, DevLogDashboardOptions options)
    {
        _endpoint = options.EndpointPath;
        _options = options.TicketAuthentication!;
        // 隔离面板路径和凭据用途，避免用长效会话再次兑换登录票据。
        var protector = provider.CreateProtector("Azrng.DevLogDashboard.v1", _endpoint);
        _ticket = protector.CreateProtector("Ticket").ToTimeLimitedDataProtector();
        _session = protector.CreateProtector("Session").ToTimeLimitedDataProtector();
    }

    public string CreateTicket() => _ticket.Protect("login", _options.TicketLifetime);

    public string CreateLoginUrl() => $"{_endpoint}/?ticket={CreateTicket()}";

    internal string CreateSession() => _session.Protect("login", _options.SessionLifetime);

    internal bool ValidateTicket(string? ticket) => Validate(_ticket, ticket);

    internal bool ValidateSession(string? session) => Validate(_session, session);

    private static bool Validate(ITimeLimitedDataProtector protector, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            return protector.Unprotect(value) == "login";
        }
        catch (CryptographicException)
        {
            // 过期、损坏和不属于当前面板的凭据统一拒绝，不记录凭据内容。
            return false;
        }
    }
}
