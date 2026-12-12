using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.RegularExpressions;

namespace Azrng.S3Store
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 注册独立的 S3 存储连接。多次注册时按注册顺序注入 <c>IEnumerable&lt;IStore&gt;</c>。
        /// </summary>
        /// <param name="services"></param>
        /// <param name="connectionString"> 格式：http(s)://ACCESS_KEY:SECRET_KEY@SERVER_ADDRESS:PORT </param>
        /// <remarks>http://admin:123456789@localhost:9000</remarks>
        public static IServiceCollection AddS3Store(this IServiceCollection services, string connectionString)
        {
            ArgumentNullException.ThrowIfNull(services);
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentNullException(nameof(connectionString));

            var match = Regex.Match(connectionString, @"^(https?://)([^:]+):([^@]+)@([^:]+:\d+)$");
            if (!match.Success)
            {
                throw new ArgumentException("无效的连接格式");
            }

            var httpStr = match.Groups[1].Value;
            services.AddS3Store((options) =>
            {
                options.Url = httpStr + match.Groups[4].Value;
                options.AccessKey = match.Groups[2].Value;
                options.SecretKey = match.Groups[3].Value;
            });
            return services;
        }

        /// <summary>
        /// 注册独立的 S3 存储连接。多次注册时按注册顺序注入 <c>IEnumerable&lt;IStore&gt;</c>。
        /// </summary>
        /// <param name="services"></param>
        /// <param name="config"></param>
        public static IServiceCollection AddS3Store(this IServiceCollection services, Action<S3StoreConfig> config)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(config);

            var s3Config = new S3StoreConfig();
            config.Invoke(s3Config);

            s3Config.ParamVerify();

            // 固定本次注册的配置，避免延迟创建客户端时读取到调用方后续修改的值。
            var url = s3Config.Url ?? throw new ArgumentNullException(nameof(s3Config.Url));
            var useHttps = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var allowInsecureTls = s3Config.AllowInsecureTls;
            var autoCreateBucket = s3Config.AutoCreateBucket;
            var credentials = new BasicAWSCredentials(s3Config.AccessKey, s3Config.SecretKey);

            // 记录各自的注册位置，避免每个 IStore 都解析到最后一组客户端和配置。
            var clientIndex = CountRegistrations<IAmazonS3>(services);
            var configIndex = CountRegistrations<GlobalConfig>(services);
            services.AddSingleton<IAmazonS3>(_ =>
            {
                var clientConfig = new AmazonS3Config { ServiceURL = url, ForcePathStyle = true };
                if (useHttps && allowInsecureTls)
                    clientConfig.HttpClientFactory = new HttpClientFactoryAcceptAllSsl();

                return new AmazonS3Client(credentials, clientConfig);
            });

            services.AddSingleton<GlobalConfig>(_ => new GlobalConfig
            {
                UseHttps = useHttps,
                AutoCreateBucket = autoCreateBucket
            });
            services.AddSingleton<IStore>(provider => new S3Store(
                provider.GetService<ILogger<S3Store>>() ?? NullLogger<S3Store>.Instance,
                provider.GetServices<IAmazonS3>().ElementAt(clientIndex),
                provider.GetServices<GlobalConfig>().ElementAt(configIndex)));
            return services;
        }

        private static int CountRegistrations<T>(IServiceCollection services)
        {
#if NET8_0_OR_GREATER
            // 带键的服务不在默认枚举中。
            return services.Count(d => d.ServiceType == typeof(T) && !d.IsKeyedService);
#else
            return services.Count(d => d.ServiceType == typeof(T));
#endif
        }
    }

    /// <summary>
    /// httpClient 接受所有ssl
    /// </summary>
    public class HttpClientFactoryAcceptAllSsl : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig)
        {
#pragma warning disable CA2000 // 丢失范围之前释放对象
            return new HttpClient(new HttpClientHandler() { ServerCertificateCustomValidationCallback = (_, _, _, _) => true });
#pragma warning restore CA2000 // 丢失范围之前释放对象
        }
    }
}
