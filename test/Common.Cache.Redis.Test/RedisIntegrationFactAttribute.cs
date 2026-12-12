using System;
using Xunit;

namespace Common.Cache.Redis.Test
{
    internal sealed class RedisIntegrationFactAttribute : FactAttribute
    {
        internal const string ConnectionStringEnvName = "COMMON_CACHE_REDIS_TEST_CONNECTION";

        public RedisIntegrationFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionStringEnvName)))
            {
                Skip = $"请设置 {ConnectionStringEnvName} 指向独立的 Redis 测试实例。";
            }
        }
    }
}
