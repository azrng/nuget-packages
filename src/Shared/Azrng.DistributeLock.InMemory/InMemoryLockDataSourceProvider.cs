using System.Diagnostics;
using Azrng.DistributeLock.Core;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Azrng.DistributeLock.InMemory
{
    internal class InMemoryLockDataSourceProvider : PollingLockDataSource
    {
        private readonly ConcurrentDictionary<string, LockEntry> _locks = new ConcurrentDictionary<string, LockEntry>();
        private readonly Timer _cleanupTimer;
        private int _cleanupScheduled;

        public InMemoryLockDataSourceProvider(ILogger logger) : base(logger)
        {
            // 计时器不应保留创建时的请求上下文，也不能让已无人使用的提供者一直存活到租期结束。
            using AsyncFlowControl? flow = ExecutionContext.IsFlowSuppressed() ? null : ExecutionContext.SuppressFlow();
            _cleanupTimer = new Timer(static state =>
            {
                if (state is WeakReference<InMemoryLockDataSourceProvider> reference && reference.TryGetTarget(out var owner))
                    owner.RemoveExpired();
            }, new WeakReference<InMemoryLockDataSourceProvider>(this), Timeout.Infinite, Timeout.Infinite);
        }

        /// <summary>
        /// 锁条目：记录持有者值与过期时间（record 值相等性用于 TryUpdate / TryRemove 的原子比较）
        /// </summary>
        private sealed record LockEntry(string Value, DateTime ExpireAtUtc);

        protected override Task<bool> TryTakeAsync(string key, string value, TimeSpan expire, Stopwatch lease, CancellationToken token)
        {
            var acquired = TryTake(key, value, expire);
            if (acquired)
                ScheduleCleanup();
            return Task.FromResult(acquired);
        }

        private void ScheduleCleanup()
        {
            // 每个提供者只安排一次扫描，避免每把锁各自占用计时器。
            if (Interlocked.CompareExchange(ref _cleanupScheduled, 1, 0) == 0)
                _cleanupTimer.Change(1000, Timeout.Infinite);
        }

        private void RemoveExpired()
        {
            var now = DateTime.UtcNow;
            foreach (var entry in _locks)
            {
                // 按完整条目比较删除，保留扫描期间刚续期或已被接管的锁。
                if (entry.Value.ExpireAtUtc <= now)
                    _locks.TryRemove(entry);
            }

            // 先允许新持有者调度，再检查是否还有条目，避免漏掉扫描期间新增的键。
            Interlocked.Exchange(ref _cleanupScheduled, 0);
            if (!_locks.IsEmpty)
                ScheduleCleanup();
        }

        public override Task<bool> ExtendLockAsync(string lockKey, string lockValue, TimeSpan extendTime)
        {
            while (true)
            {
                // 只允许持有者续期，且已过期的锁不再续期（与 Redis / PG 语义保持一致）
                if (!_locks.TryGetValue(lockKey, out var existing) || existing.Value != lockValue ||
                    existing.ExpireAtUtc <= DateTime.UtcNow)
                {
                    return Task.FromResult(false);
                }

                var updated = existing with { ExpireAtUtc = DateTime.UtcNow.Add(extendTime) };
                if (_locks.TryUpdate(lockKey, updated, existing))
                    return Task.FromResult(true);
            }
        }

        public override Task ReleaseLockAsync(string lockKey, string lockValue)
        {
            while (true)
            {
                // 只删除自己持有的锁，避免释放已被他人接管的锁
                if (!_locks.TryGetValue(lockKey, out var existing) || existing.Value != lockValue)
                    return Task.CompletedTask;

                if (_locks.TryRemove(KeyValuePair.Create(lockKey, existing)))
                    return Task.CompletedTask;
            }
        }

        /// <summary>
        /// 尝试加锁：键不存在直接加；已存在但过期则原子接管
        /// </summary>
        private bool TryTake(string lockKey, string lockValue, TimeSpan expireTime)
        {
            var entry = new LockEntry(lockValue, DateTime.UtcNow.Add(expireTime));
            var existing = _locks.GetOrAdd(lockKey, entry);
            if (ReferenceEquals(existing, entry))
                return true;
            if (existing.ExpireAtUtc > DateTime.UtcNow)
                return false;

            // 若扫描恰好移除了旧条目，仍可直接写入空位，避免零等待取锁误报冲突。
            return _locks.TryUpdate(lockKey, entry, existing) || _locks.TryAdd(lockKey, entry);
        }
    }
}
