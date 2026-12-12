namespace Azrng.DistributeLock.Redis.Test;

internal sealed class RedisFactAttribute : FactAttribute
{
    public RedisFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("AZRNG_LOCK_REDIS_CONN")))
            Skip = "请设置 AZRNG_LOCK_REDIS_CONN 指向独立的 Redis 测试实例";
    }
}
