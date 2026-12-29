namespace Azrng.DevLogDashboard.Authentication;

/// <summary>
/// 为已获宿主授权的调用方签发仪表板登录凭据，仅在启用票据认证时注册。
/// </summary>
public interface IDevLogDashboardTicketService
{
    /// <summary>
    /// 创建有效期内可重复使用的登录票据，返回值应按敏感凭据处理。
    /// </summary>
    string CreateTicket();

    /// <summary>
    /// 创建包含 EndpointPath 和票据的应用相对地址，不含域名和宿主 PathBase。
    /// </summary>
    string CreateLoginUrl();
}
