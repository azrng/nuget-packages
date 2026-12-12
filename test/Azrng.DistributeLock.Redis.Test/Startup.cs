using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit.DependencyInjection.Logging;

namespace Azrng.DistributeLock.Redis.Test
{
    public class Startup
    {
        public void ConfigureHost(IHostBuilder hostBuilder) { }

        public void ConfigureServices(IServiceCollection services)
        {
            var conn = Environment.GetEnvironmentVariable("AZRNG_LOCK_REDIS_CONN");
            if (!string.IsNullOrWhiteSpace(conn))
                services.AddRedisLockProvider(conn);
            services.AddLogging(x => x.AddXunitOutput());
        }
    }
}