using Azrng.Cache.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

namespace Common.Cache.Redis.Test
{
    public class ServiceCollectionExtensionsTest
    {
        [Fact]
        public void AddRedisCacheStore_RegistersSingleSharedProvider()
        {
            var services = new ServiceCollection();
            services.AddLogging();

            services.AddRedisCacheStore();
            services.AddSingleton(sp => new RedisManage(
                NullLogger<RedisManage>.Instance, sp.GetRequiredService<IOptions<RedisCacheOptions>>(),
                new FakeRedisConnectionFactory(() =>
                    new FakeRedisConnection(new FakeRedisDatabase(), new FakeRedisSubscriber()))));

            using var serviceProvider = services.BuildServiceProvider();
            var cacheProvider = serviceProvider.GetRequiredService<ICacheProvider>();
            var redisProvider = serviceProvider.GetRequiredService<IRedisProvider>();

            Assert.Same(redisProvider, cacheProvider);

            var cacheProviderRegistrations = services.Where(descriptor => descriptor.ServiceType == typeof(ICacheProvider)).ToList();
            Assert.Single(cacheProviderRegistrations);
            Assert.Equal(ServiceLifetime.Singleton, cacheProviderRegistrations[0].Lifetime);
        }
    }
}
