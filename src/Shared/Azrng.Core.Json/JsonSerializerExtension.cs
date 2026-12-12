using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Azrng.Core.Json
{
    /// <summary>
    /// json序列化扩展
    /// </summary>
    public static class JsonSerializerExtension
    {
        /// <summary>
        /// 配置System.Text.Json序列化
        /// </summary>
        /// <param name="services"></param>
        /// <param name="configureOptions"></param>
        public static void ConfigureDefaultJson(this IServiceCollection services,
                                                Action<DefaultJsonSerializerOptions>? configureOptions = null)
        {
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IJsonSerializer, SysTextJsonSerializer>());
            var options = services.AddOptions<DefaultJsonSerializerOptions>();
            if (configureOptions is not null)
                options.Configure(configureOptions);
        }
    }
}
