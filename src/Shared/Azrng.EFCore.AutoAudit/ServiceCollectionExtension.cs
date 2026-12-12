using Microsoft.EntityFrameworkCore;
using Azrng.Core.Model;
using Azrng.EFCore.AutoAudit.Config;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Azrng.EFCore.AutoAudit;

public static class ServiceCollectionExtension
{
    /// <summary>
    /// 添加EF自动审计
    /// </summary>
    /// <param name="services"></param>
    /// <param name="configAction"></param>
    /// <param name="databaseType"></param>
    /// <returns></returns>
    public static IServiceCollection AddEFCoreAutoAudit(this IServiceCollection services,
                                                        Action<IAuditConfigBuilder> configAction, DatabaseType databaseType)
    {
        ArgumentNullException.ThrowIfNull(configAction);

        services.TryAddTransient<AuditInterceptor>();
        AuditConfig.Configure(services, configAction, databaseType);
        // 与 Common.EFCore 的可选集成，两个包不需要互相引用。
        services.AddKeyedScoped<Action<DbContext>>("Azrng.EFCore.AutoAudit.BindScope", (sp, _) =>
        {
            var options = sp.GetRequiredService<AuditConfigOptions>();
            return context => options.BindScope(context, sp);
        });

        return services;
    }
}