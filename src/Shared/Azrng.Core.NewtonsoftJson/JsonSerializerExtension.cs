using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Azrng.Core.NewtonsoftJson
{
    /// <summary>
    /// json序列化扩展
    /// </summary>
    public static class JsonSerializerExtension
    {
        /// <summary>
        /// 配置NewtonsoftJson序列化
        /// </summary>
        /// <param name="services"></param>
        /// <param name="configureOptions"></param>
        public static void ConfigureNewtonsoftJson(this IServiceCollection services,
                                                   Action<JsonNetSerializerOptions>? configureOptions = null)
        {
            services.TryAddEnumerable(ServiceDescriptor.Scoped<IJsonSerializer, NewtonsoftJsonSerializer>());
            var options = services.AddOptions<JsonNetSerializerOptions>();
            if (configureOptions is not null)
                options.Configure(configureOptions);
        }
    }
}
