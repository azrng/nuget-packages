using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Azrng.DevLogDashboard.Options;

/// <summary>
/// DevLogDashboard 配置选项
/// </summary>
public class DevLogDashboardOptions
{
    private const string DefaultPath = "/dev-logs";

    /// <summary>
    /// 仪表板访问路径
    /// </summary>
    public string EndpointPath { get; set; } = DefaultPath;

    /// <summary>
    /// 最大存储日志条数（默认：10000）
    /// </summary>
    public int MaxLogCount { get; set; } = 10000;

    /// <summary>
    /// 启用后仅记录 Warning 及以上级别，并同时遵守 MinLogLevel，默认关闭。
    /// </summary>
    public bool OnlyLogErrors { get; set; } = false;

    /// <summary>
    /// 应用日志、请求结束和异常日志的最低级别，默认为 Trace。
    /// </summary>
    public LogLevel MinLogLevel { get; set; } = LogLevel.Trace;

    internal bool IsEnabled(LogLevel level)
    {
        return level != LogLevel.None && level >= MinLogLevel && (!OnlyLogErrors || level >= LogLevel.Warning);
    }

    /// <summary>
    /// Basic 认证配置
    /// </summary>
    public DevLogDashboardBasicAuthenticationOptions? BasicAuthentication { get; set; }

    /// <summary>
    /// 配置后允许使用短期票据登录，未同时配置 Basic 时仅接受票据及其会话。
    /// </summary>
    public DevLogDashboardTicketAuthenticationOptions? TicketAuthentication { get; set; }

    /// <summary>
    /// 忽略的路径（不记录日志）
    /// </summary>
    public ICollection<string> IgnoredPaths { get; set; } = new[]
                                                            {
                                                                "/health",
                                                                "/healthz",
                                                                "/ready",
                                                                "/metrics",
                                                                "/dev-logs",
                                                                "/favicon.ico"
                                                            }.ToList();

    /// <summary>
    /// 应用名称（可选）
    /// </summary>
    public string? ApplicationName { get; set; }

    /// <summary>
    /// 应用版本（可选）
    /// </summary>
    public string? ApplicationVersion { get; set; }

    /// <summary>
    /// 结构化属性最大序列化长度（默认：2048 字符）
    /// </summary>
    public int MaxPropertySerializationLength { get; set; } = 2048;

    /// <summary>
    /// 是否完全跳过结构化属性的序列化（默认：false）
    /// 设为 true 可显著提升性能，但会丢失结构化属性数据
    /// </summary>
    public bool SkipStructuredProperties { get; set; } = false;
}
