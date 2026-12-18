using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.Cache.MemoryCache
{
    public sealed class MemoryCacheKeyManager
    {
        private readonly ConcurrentDictionary<string, KeyRegistration> _trackedKeys = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, KeyLock> _keyLocks = new(StringComparer.Ordinal);

        public void TrackKey(string key)
        {
            if (!string.IsNullOrWhiteSpace(key))
                _trackedKeys[key] = new KeyRegistration(null);
        }

        internal KeyRegistration? GetRegistration(string key) => _trackedKeys.GetValueOrDefault(key);

        internal DateTimeOffset? GetExpiration(string key) => GetRegistration(key)?.Expiration;

        internal void TrackKey(string key, KeyRegistration registration)
        {
            _trackedKeys[key] = registration;
            // 容量不足或立即过期时，驱逐回调可能先于写入返回。
            if (registration.Evicted)
                UntrackKey(key, registration);
        }

        internal void UntrackKey(string key, KeyRegistration registration)
        {
            registration.Evicted = true;
            // 旧条目的异步回调不能删除同名新条目，即使两者的过期时间相同。
            _trackedKeys.TryRemove(new KeyValuePair<string, KeyRegistration>(key, registration));
        }

        internal sealed class KeyRegistration
        {
            internal KeyRegistration(DateTimeOffset? expiration) => Expiration = expiration;
            internal DateTimeOffset? Expiration { get; }
            internal volatile bool Evicted;
        }

        public void UntrackKey(string key)
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                _trackedKeys.TryRemove(key, out _);
            }
        }

        public List<string> GetAllKeys()
        {
            return _trackedKeys.Keys.OrderBy(key => key, StringComparer.Ordinal).ToList();
        }

        public async Task<T> ExecuteSynchronizedAsync<T>(string key, Func<Task<T>> action)
        {
            ArgumentNullException.ThrowIfNull(action);

            var keyLock = RentKeyLock(key);
            await keyLock.Semaphore.WaitAsync();
            try
            {
                return await action();
            }
            finally
            {
                keyLock.Semaphore.Release();
                ReleaseKeyLock(key, keyLock);
            }
        }

        // 回源可能长时间等待，显式写入只与同键的其他变更互斥，不等待数据工厂。
        internal async Task<T> ExecuteMutationAsync<T>(string key, Func<T> action)
        {
            var keyLock = RentKeyLock(key);
            await keyLock.Mutation.WaitAsync().ConfigureAwait(false);
            try
            {
                return action();
            }
            finally
            {
                keyLock.Mutation.Release();
                ReleaseKeyLock(key, keyLock);
            }
        }

        internal int SynchronizedKeyCount => _keyLocks.Count;

        private KeyLock RentKeyLock(string key)
        {
            while (true)
            {
                var keyLock = _keyLocks.GetOrAdd(key, _ => new KeyLock());
                lock (keyLock.SyncRoot)
                {
                    if (!keyLock.Removed)
                    {
                        keyLock.RefCount++;
                        return keyLock;
                    }
                }
            }
        }

        private void ReleaseKeyLock(string key, KeyLock keyLock)
        {
            lock (keyLock.SyncRoot)
            {
                keyLock.RefCount--;
                if (keyLock.RefCount != 0)
                {
                    return;
                }

                keyLock.Removed = true;
                _keyLocks.TryRemove(new KeyValuePair<string, KeyLock>(key, keyLock));
            }

            keyLock.Semaphore.Dispose();
            keyLock.Mutation.Dispose();
        }

        private sealed class KeyLock
        {
            public SemaphoreSlim Semaphore { get; } = new(1, 1);

            public SemaphoreSlim Mutation { get; } = new(1, 1);

            public object SyncRoot { get; } = new();

            public int RefCount { get; set; }

            public bool Removed { get; set; }
        }
    }
}
