using Azrng.DistributeLock.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Azrng.DistributeLock.Redis.Test;

/// <summary>
/// 注册参数校验测试
/// </summary>
public class RegistrationValidationTest
{
    [Fact]
    public void RepeatedRegistrationKeepsFirstSettings()
    {
        var services = new ServiceCollection();
        services.AddRedisLockProvider("localhost", TimeSpan.FromSeconds(2));
        services.AddRedisLockProvider("localhost", TimeSpan.FromSeconds(8));
        Assert.Single(services.Where(x => x.ServiceType == typeof(ILockProvider)));
        Assert.Single(services.Where(x => x.ServiceType == typeof(ConnectionMultiplexer)));
        using var container = services.BuildServiceProvider();
        Assert.Equal(TimeSpan.FromSeconds(2), container.GetRequiredService<IOptions<RedisLockOptions>>().Value.DefaultExpireTime);
    }

    /// <summary>
    /// 空连接字符串注册时直接抛出异常
    /// </summary>
    [Fact]
    public void EmptyConnectionString_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddRedisLockProvider(""));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddRedisLockProvider("  "));
    }

    /// <summary>
    /// 非法默认过期时间注册时直接抛出异常
    /// </summary>
    [Fact]
    public void InvalidDefaultExpireTime_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ServiceCollection().AddRedisLockProvider("localhost:6379", TimeSpan.Zero));
    }
}
