using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.Cache.MemoryCache
{
    /// <summary>
    /// 内存缓存实现
    /// </summary>
    public class MemoryCacheProvider : IMemoryCacheProvider
    {
        private readonly IMemoryCache _cache;
        private readonly MemoryCacheOptions _memoryConfig;
        private readonly ILogger<MemoryCacheProvider> _logger;
        private readonly MemoryCacheKeyManager _keyManager;

        public MemoryCacheProvider(IMemoryCache memoryCache,
                                   IOptions<MemoryCacheOptions> options,
                                   ILogger<MemoryCacheProvider> logger,
                                   MemoryCacheKeyManager keyManager)
        {
            _cache = memoryCache ?? throw new ArgumentNullException(nameof(memoryCache));
            _memoryConfig = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _keyManager = keyManager ?? throw new ArgumentNullException(nameof(keyManager));
        }

        public Task<string?> GetAsync(string key) => GetAsync<string>(key);

        public Task<T?> GetAsync<T>(string key)
        {
            EnsureKey(key);
            return Task.FromResult(ExecuteCacheOperation(() =>
                TryReadValue(key, out T? value, throwOnTypeMismatch: true) ? value : default, default(T)));
        }

        public Task<T> GetOrCreateAsync<T>(string key, Func<T> getData, TimeSpan? expiry = null)
        {
            ArgumentNullException.ThrowIfNull(getData);
            return GetOrCreateInternalAsync(key, () => Task.FromResult(getData()), expiry);
        }

        public Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> getData, TimeSpan? expiry = null)
        {
            ArgumentNullException.ThrowIfNull(getData);
            return GetOrCreateInternalAsync(key, getData, expiry);
        }

        public Task<bool> SetAsync(string key, string value, TimeSpan? expiry = null)
        {
            return SetAsync<string>(key, value, expiry);
        }

        public Task<bool> SetAsync<T>(string key, T value, TimeSpan? expiry = null)
        {
            EnsureKey(key);

            if (!ShouldCacheValue(value))
            {
                _logger.LogInformation("{Reason}，不写入内存缓存，key:{Key}", GetSkipCacheReason(value), key);
                return Task.FromResult(false);
            }

            return _keyManager.ExecuteMutationAsync(key, () => ExecuteCacheOperation(() =>
            {
                SetCore(key, value, expiry ?? _memoryConfig.DefaultExpiry);
                return true;
            }, false));
        }

        public Task<bool> RemoveAsync(string key)
        {
            EnsureKey(key);
            return _keyManager.ExecuteMutationAsync(key, () => ExecuteCacheOperation(() =>
            {
                _cache.Remove(key);
                _keyManager.UntrackKey(key);
                return true;
            }, false));
        }

        public async Task<int> RemoveAsync(IEnumerable<string> keys)
        {
            if (keys is null)
            {
                throw new ArgumentNullException(nameof(keys));
            }

            var keyList = keys
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            return await RemoveKeysAsync(keyList) ?? 0;
        }

        private async Task<int?> RemoveKeysAsync(IEnumerable<string> keys)
        {
            var removedCount = 0;
            foreach (var item in keys)
            {
                // 逐键释放，避免不同批次以相反顺序持有多个键的锁。
                var existed = await _keyManager.ExecuteMutationAsync(item, () => ExecuteCacheOperation<bool?>(() =>
                {
                    var found = _cache.TryGetValue(item, out _);
                    _cache.Remove(item);
                    _keyManager.UntrackKey(item);
                    return found;
                }, null));
                if (!existed.HasValue)
                    return null;
                if (existed.Value)
                {
                    removedCount++;
                }
            }

            return removedCount;
        }

        public async Task<bool> RemoveMatchKeyAsync(string prefixMatchStr)
        {
            EnsureKey(prefixMatchStr, nameof(prefixMatchStr));

            var matcher = BuildWildcardRegex(prefixMatchStr);
            var cacheKeys = GetAllKeys();
            var matchedKeys = cacheKeys.Where(key => matcher.IsMatch(key)).ToArray();

            return (await RemoveKeysAsync(matchedKeys)).HasValue;
        }

        public Task<bool> ExpireAsync(string key, TimeSpan expire)
        {
            EnsureKey(key);
            return _keyManager.ExecuteMutationAsync(key, () => ExecuteCacheOperation(() =>
            {
                if (_cache.TryGetValue(key, out var value))
                {
                    SetCore(key, value, expire);
                    return true;
                }

                _keyManager.UntrackKey(key);
                return false;
            }, false));
        }

        public Task<bool> ExistAsync(string key)
        {
            EnsureKey(key);
            return Task.FromResult(ExecuteCacheOperation(() => _cache.TryGetValue(key, out _), false));
        }

        public Task<long> IncrementAsync(string key, long value = 1)
        {
            return IncrementCoreAsync(key, value);
        }

        public Task<long> DecrementAsync(string key, long value = 1)
        {
            return IncrementCoreAsync(key, checked(-value));
        }

        private async Task<long> IncrementCoreAsync(string key, long delta)
        {
            EnsureKey(key);

            // 快路径：计数器已存在时直接原子累加，不重建缓存条目，已设置的过期时间保持不变。
            if (_cache.TryGetValue(key, out var existing) && existing is CounterBox fastBox)
            {
                return fastBox.Add(delta);
            }

            // 慢路径：首次创建或从已有整数值迁移，按 key 加锁保证计数器只创建一次。
            return await _keyManager.ExecuteMutationAsync(key, () =>
            {
                if (_cache.TryGetValue(key, out var current) && current is CounterBox lockedBox)
                {
                    return lockedBox.Add(delta);
                }

                long initial = 0;
                if (current is not null && !TryConvertToInt64(current, out initial))
                {
                    throw new InvalidOperationException($"缓存值不是整数，无法执行自增/自减，key:{key}");
                }

                // 新建计数器不过期；迁移普通整数时沿用原来的绝对截止时间。
                var expiration = current == null ? null : _keyManager.GetExpiration(key);
                var result = checked(initial + delta);
                SetWithExpiration(key, new CounterBox { Value = result }, expiration);
                // 发布后其他线程可能已修改计数，必须返回本次操作自己的结果。
                return result;
            });
        }

        private static bool TryConvertToInt64(object value, out long result)
        {
            switch (value)
            {
                case long longValue:
                    result = longValue;
                    return true;
                case int intValue:
                    result = intValue;
                    return true;
                case short shortValue:
                    result = shortValue;
                    return true;
                case byte byteValue:
                    result = byteValue;
                    return true;
                case string str when long.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed):
                    result = parsed;
                    return true;
                default:
                    result = 0;
                    return false;
            }
        }

        public Task<Dictionary<string, object>> GetAllAsync(IEnumerable<string> keys)
        {
            ArgumentNullException.ThrowIfNull(keys);

            var requestedKeys = keys.ToArray();
            return Task.FromResult(ExecuteCacheOperation(() =>
            {
                var dict = new Dictionary<string, object>();
                foreach (var item in requestedKeys)
                {
                    if (!string.IsNullOrWhiteSpace(item) && _cache.TryGetValue(item, out var value))
                    {
                        dict[item] = value is CounterBox box ? Interlocked.Read(ref box.Value) : value!;
                    }
                }

                return dict;
            }, null) ?? new Dictionary<string, object>());
        }

        public async Task RemoveAllKeyAsync()
        {
            await RemoveKeysAsync(GetAllKeys());
        }

        public List<string> GetAllKeys()
        {
            return _keyManager.GetAllKeys();
        }

        private async Task<T> GetOrCreateInternalAsync<T>(string key, Func<Task<T>> getData, TimeSpan? expiry)
        {
            EnsureKey(key);
            ValidateValueType<T>();

            try
            {
                if (TryGetCachedValue(key, out T? cachedValue))
                {
                    return cachedValue!;
                }
            }
            catch (CacheProviderException ex)
            {
                _logger.LogError(ex, "内存缓存读取失败 key:{Key} message:{Message}", key, ex.GetExceptionAndStack());
                if (_memoryConfig.FailThrowException)
                {
                    throw;
                }

                // 缓存读失败降级为未命中：直接回源返回真实数据，不再尝试写缓存。
                return await getData();
            }

            var effectiveExpiry = expiry ?? _memoryConfig.DefaultExpiry;
            return (await _keyManager.ExecuteSynchronizedAsync(key, async () =>
            {
                var observed = _keyManager.GetRegistration(key);
                try
                {
                    if (TryGetCachedValue(key, out T? lockedCachedValue))
                    {
                        return lockedCachedValue!;
                    }
                }
                catch (CacheProviderException ex)
                {
                    _logger.LogError(ex, "内存缓存读取失败 key:{Key} message:{Message}", key, ex.GetExceptionAndStack());
                    if (_memoryConfig.FailThrowException)
                    {
                        throw;
                    }

                    return await getData();
                }

                var value = await getData();
                if (ShouldCacheValue(value))
                {
                    try
                    {
                        await _keyManager.ExecuteMutationAsync(key, () =>
                        {
                            // 允许替换读到的类型不匹配条目，但保留回源期间写入的新版本。
                            var current = _keyManager.GetRegistration(key);
                            if (current != null && !ReferenceEquals(current, observed))
                                return false;

                            SetCore(key, value, effectiveExpiry);
                            return true;
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "内存缓存写入失败 key:{Key} message:{Message}", key, ex.GetExceptionAndStack());
                        if (_memoryConfig.FailThrowException)
                        {
                            throw new CacheProviderException("内存缓存写入失败", ex);
                        }

                        // 写失败时已取得真实数据，降级为不缓存，仍返回数据。
                    }
                }
                else
                {
                    _logger.LogInformation("{Reason}，不写入内存缓存，key:{Key}", GetSkipCacheReason(value), key);
                }

                return value!;
            }))!;
        }

        private bool TryGetCachedValue<T>(string key, out T? value)
        {
            try
            {
                return TryReadValue(key, out value);
            }
            catch (Exception ex)
            {
                throw new CacheProviderException("内存缓存读取失败", ex);
            }
        }

        private bool TryReadValue<T>(string key, out T? value, bool throwOnTypeMismatch = false)
        {
            if (_cache.TryGetValue(key, out var raw))
            {
                if (raw is CounterBox box)
                {
                    var target = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);
                    value = (T?)Convert.ChangeType(Interlocked.Read(ref box.Value), target, CultureInfo.InvariantCulture);
                    return true;
                }

                if (raw is T typed)
                {
                    value = typed;
                    return true;
                }

                // 普通读取保持原有强制转换语义，GetOrCreate 则把类型不匹配视为未命中。
                if (throwOnTypeMismatch && raw != null)
                {
                    throw new InvalidCastException($"缓存值无法转换为 {typeof(T).Name}");
                }
            }

            value = default;
            return false;
        }

        private TResult ExecuteCacheOperation<TResult>(Func<TResult> operation, TResult fallback)
        {
            try
            {
                return operation();
            }
            catch (Exception ex)
            {
                _logger.LogError("内存缓存操作失败，异常类型：{ErrorType}", ex.GetType().Name);
                if (_memoryConfig.FailThrowException)
                {
                    throw;
                }

                return fallback;
            }
        }

        private void SetCore<T>(string key, T value, TimeSpan expiry)
        {
            if (expiry <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(expiry));
            }

            SetWithExpiration(key, value, DateTimeOffset.UtcNow.Add(expiry));
        }

        private void SetWithExpiration<T>(string key, T value, DateTimeOffset? expiration)
        {
            var options = new MemoryCacheEntryOptions { AbsoluteExpiration = expiration };
            var registration = new MemoryCacheKeyManager.KeyRegistration(expiration);
            var manager = _keyManager;
            options.RegisterPostEvictionCallback((_, _, _, _) => manager.UntrackKey(key, registration));

            _cache.Set(key, value, options);
            _keyManager.TrackKey(key, registration);
        }

        /// <summary>
        /// 验证值类型
        /// </summary>
        /// <typeparam name="TResult"></typeparam>
        /// <exception cref="InvalidOperationException"></exception>
        private static void ValidateValueType<TResult>()
        {
            var typeResult = typeof(TResult);
            if (typeResult == typeof(IEnumerable) || typeResult == typeof(IQueryable))
            {
                throw new InvalidOperationException($"TResult of {typeResult} is not allowed, please use List<T> or T[] instead.");
            }

            if (!typeResult.IsGenericType)
            {
                return;
            }

            var genericTypeDefinition = typeResult.GetGenericTypeDefinition();
            if (genericTypeDefinition == typeof(IEnumerable<>) ||
                genericTypeDefinition == typeof(IAsyncEnumerable<>) ||
                genericTypeDefinition == typeof(IQueryable<>))
            {
                throw new InvalidOperationException($"TResult of {typeResult} is not allowed, please use List<T> or T[] instead.");
            }
        }

        private static void EnsureKey(string key, string paramName = "key")
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentNullException(paramName);
            }
        }

        private static Regex BuildWildcardRegex(string pattern)
        {
            var builder = new StringBuilder(@"\A");
            var insideCharacterGroup = false;

            foreach (var ch in pattern)
            {
                if (!insideCharacterGroup)
                {
                    switch (ch)
                    {
                        case '*':
                            builder.Append(".*");
                            continue;
                        case '?':
                            builder.Append('.');
                            continue;
                        case '[':
                            insideCharacterGroup = true;
                            builder.Append('[');
                            continue;
                    }
                }
                else if (ch == ']')
                {
                    insideCharacterGroup = false;
                    builder.Append(']');
                    continue;
                }

                builder.Append(insideCharacterGroup ? ch : Regex.Escape(ch.ToString()));
            }

            builder.Append(@"\z");

            try
            {
                // 匹配删除是低频操作，无需 Compiled；加超时防御异常模式导致的回溯放大
                return new Regex(builder.ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline,
                    TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException ex)
            {
                // 典型场景：[ 未闭合导致生成的正则非法
                throw new ArgumentException($"通配符模式不合法：{pattern}", nameof(pattern), ex);
            }
        }

        private static bool IsCollectionType(Type type)
        {
            return type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type);
        }

        private static bool IsEmptyCollectionOrString<T>(T value)
        {
            if (value == null)
            {
                return true;
            }

            if (value is string str)
            {
                return string.IsNullOrEmpty(str);
            }

            var runtimeType = value.GetType();
            if (!IsCollectionType(runtimeType))
            {
                return false;
            }

            if (value is IEnumerable enumerable)
            {
                foreach (var _ in enumerable)
                {
                    return false;
                }

                return true;
            }

            return false;
        }

        private bool ShouldCacheValue<T>(T value)
        {
            if (value == null)
            {
                return false;
            }

            return _memoryConfig.CacheEmptyCollections || !IsEmptyCollectionOrString(value);
        }

        private string GetSkipCacheReason<T>(T value)
        {
            if (value == null)
            {
                return "查询结果为空";
            }

            if (!_memoryConfig.CacheEmptyCollections && IsEmptyCollectionOrString(value))
            {
                return "查询结果为空集合/空字符串且配置为不缓存";
            }

            return "其他原因";
        }

        /// <summary>
        /// 计数器容器：Value 通过 Interlocked 原子累加，条目本身在自增时不重建，从而保留过期时间。
        /// 使用字段而非属性，Interlocked 需要 ref 访问。
        /// </summary>
        private sealed class CounterBox
        {
            public long Value;

            public long Add(long delta)
            {
                // Interlocked.Add 溢出会回绕；先检查再原子替换，失败时不污染原值。
                while (true)
                {
                    var current = Interlocked.Read(ref Value);
                    var next = checked(current + delta);
                    if (Interlocked.CompareExchange(ref Value, next, current) == current)
                    {
                        return next;
                    }
                }
            }
        }

        private sealed class CacheProviderException : Exception
        {
            public CacheProviderException(string message, Exception innerException) : base(message, innerException)
            {
            }
        }
    }
}
