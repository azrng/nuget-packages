using Azrng.Core.Model;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.EFCore.AutoAudit.Config;

/// <summary>
/// 审计配置
/// </summary>
public static class AuditConfig
{
    /// <summary>
    /// 保留旧的进程级手动开关，各容器的过滤器和用户解析器独立保存。
    /// </summary>
    internal static volatile bool AuditEnabled = true;

    /// <summary>
    /// 启用审计
    /// </summary>
    public static void EnableAudit()
    {
        AuditEnabled = true;
    }

    /// <summary>
    /// 禁用审计
    /// </summary>
    public static void DisableAudit()
    {
        AuditEnabled = false;
    }

    /// <summary>
    /// 配置审计信息
    /// </summary>
    /// <param name="services"></param>
    /// <param name="configAction"></param>
    /// <param name="databaseType"></param>
    public static void Configure(IServiceCollection services, Action<IAuditConfigBuilder>? configAction, DatabaseType databaseType)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (configAction is null)
            return;

        var builder = new AuditConfigBuilder(services);
        configAction.Invoke(builder);
        services.AddSingleton(sp =>
        {
            var options = builder.Build();
            options.DatabaseType = databaseType;
            options.RootProvider = sp;
            return options;
        });
    }
}