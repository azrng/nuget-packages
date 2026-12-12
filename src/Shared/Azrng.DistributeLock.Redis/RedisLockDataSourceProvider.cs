using System.Diagnostics;
using Azrng.DistributeLock.Core;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Azrng.DistributeLock.Redis;

/// <summary>
/// Redis 锁操作，续期和释放都由服务端原子校验锁值。
/// </summary>
internal class RedisLockDataSourceProvider(IDatabase database, ConnectionMultiplexer connection, ILogger logger)
    : PollingLockDataSource(logger)
{
    protected override Task<bool> TryTakeAsync(string key, string value, TimeSpan expire, Stopwatch lease, CancellationToken token)
    {
        if (!connection.IsConnected)
            throw new InvalidOperationException("Redis连接不可用，无法获取锁");

        return WaitForResultAsync(database.LockTakeAsync(key, value, expire), key, value, token);
    }

    public override Task ReleaseLockAsync(string lockKey, string lockValue)
        => database.LockReleaseAsync(lockKey, lockValue);

    public override Task<bool> ExtendLockAsync(string lockKey, string lockValue, TimeSpan extendTime)
        => database.LockExtendAsync(lockKey, lockValue, extendTime);
}
