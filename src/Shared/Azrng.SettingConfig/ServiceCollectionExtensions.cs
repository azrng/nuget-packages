using System.Data;
using Azrng.Dapper.Repository;
using Azrng.SettingConfig.Controller;
using Azrng.SettingConfig.Interface;
using Azrng.SettingConfig.Service;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Azrng.SettingConfig;

/// <summary>
/// 服务集合扩展
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// 添加配置服务（使用默认回调接口）
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="setupAction">配置选项设置</param>
    /// <exception cref="ArgumentNullException">当参数为空时抛出</exception>
    public static void AddSettingConfig(this IServiceCollection services,
        Action<DashboardOptions> setupAction)
    {
        services.AddSettingConfig<DefaultConnectInterface>(setupAction);
    }

    /// <summary>
    /// 添加配置服务（使用自定义回调接口）
    /// </summary>
    /// <param name="services">服务集合</param>
    /// <param name="setupAction">配置选项设置</param>
    /// <exception cref="ArgumentNullException">当参数为空时抛出</exception>
    public static void AddSettingConfig<TConnectInterface>(this IServiceCollection services,
        Action<DashboardOptions> setupAction) where TConnectInterface : class, IConnectInterface
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(setupAction);
        var options = new DashboardOptions();
        setupAction(options);
        options.ParamVerify();

        services.AddControllers(mvc => mvc.Conventions.Add(new SettingRouteConvention(options.ApiRoutePrefix)))
            .AddApplicationPart(typeof(SystemSettingController).Assembly);
        services.AddSingleton(Options.Create(options));
        services.AddHttpContextAccessor();

        // 配置库使用独立连接，兼容未注册业务数据库的旧宿主。
        services.TryAddScoped<IDbConnection>(_ => new NpgsqlConnection(options.DbConnectionString));
        services.TryAddScoped<IDapperRepository, DapperRepository>();
        services.AddScoped<SettingDatabase>(_ => new SettingDatabase(options.DbConnectionString));
        services.TryAddScoped<IConnectInterface, TConnectInterface>();
        services.TryAddScoped<IDataSourceProvider, PgsqlDataSourceProvider>();
        services.TryAddScoped<IConfigSettingService, ConfigSettingService>();
        services.TryAddScoped<IConfigExternalProvideService, ConfigExternalProvideService>();
        services.TryAddSingleton<ManifestResourceService>();
        services.AddDistributedMemoryCache();
    }

    // MVC 按宿主构造路由模型，避免静态字段把不同宿主的路由串在一起。
    private sealed class SettingRouteConvention : IApplicationModelConvention
    {
        private readonly string _prefix;

        public SettingRouteConvention(string prefix) => _prefix = prefix.TrimEnd('/');

        public void Apply(ApplicationModel application)
        {
            foreach (var controller in application.Controllers.Where(c => c.ControllerType == typeof(SystemSettingController)))
            {
                foreach (var selector in controller.Selectors)
                {
                    if (selector.AttributeRouteModel != null)
                        selector.AttributeRouteModel.Template = _prefix;
                }
            }
        }
    }
}
