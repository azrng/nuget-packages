namespace Azrng.DevLogDashboard.Options;

/// <summary>
/// 仪表板票据认证配置，注册时两个有效期都必须大于零。
/// </summary>
public class DevLogDashboardTicketAuthenticationOptions
{
    /// <summary>
    /// 允许重复登录的票据有效期，默认一分钟。
    /// </summary>
    public TimeSpan TicketLifetime { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// 每次登录后会话的固定有效期，默认两小时。
    /// </summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromHours(2);
}
