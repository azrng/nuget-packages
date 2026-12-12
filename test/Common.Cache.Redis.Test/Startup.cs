using Microsoft.Extensions.DependencyInjection;
using Xunit.DependencyInjection.Logging;

namespace Common.Cache.Redis.Test
{
    public class Startup
    {
        public void ConfigureServices(IServiceCollection services)
        {
            services.AddLogging(x => x.AddXunitOutput());
            var connectionString = Environment.GetEnvironmentVariable(RedisIntegrationFactAttribute.ConnectionStringEnvName);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return;
            }

            services.AddRedisCacheStore(x =>
            {
                x.ConnectionString = connectionString;
                x.KeyPrefix = "azrng";
                x.CacheEmptyCollections = false;
                x.InitErrorIntervalSecond = 0;
            });
        }
    }
}