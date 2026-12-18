using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using StackExchange.Redis;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Common.Cache.Redis
{
    public class RedisProvider : IRedisProvider
    {
        private readonly RedisCacheOptions _redisConfig;
        private readonly RedisManage _redisManage;
        private readonly ILogger<RedisProvider> _logger;
        private readonly ConcurrentDictionary<string, ChannelSubscription> _activeSubscriptions = new();

        public RedisProvider(IOptions<RedisCacheOptions> options,
                             RedisManage redisManage,
                             ILogger<RedisProvider> logger)
        {
            _redisConfig = options?.Value ?? throw new ArgumentNullException(nameof(options));
            _redisManage = redisManage ?? throw new ArgumentNullException(nameof(redisManage));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public Task<string?> GetAsync(string key) => GetAsync<string>(key);

        public async Task<T?> GetAsync<T>(string key)
        {
            EnsureKey(key);

            try
            {
                var database = await _redisManage.GetDatabaseAsync();
                var redisValue = await database.StringGetAsync(GetKey(key));
                return !redisValue.IsNull && TryReadCacheValue(redisValue, out T? value) ? value : default;
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存读取失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return default;
            }
        }

        public Task<T> GetOrCreateAsync<T>(string key, Func<T> getData, TimeSpan? expiry = null)
        {
            if (getData == null)
            {
                throw new ArgumentNullException(nameof(getData));
            }

            return GetOrCreateInternalAsync(key, () => Task.FromResult(getData()), expiry);
        }

        public Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> getData, TimeSpan? expiry = null)
        {
            if (getData == null)
            {
                throw new ArgumentNullException(nameof(getData));
            }

            return GetOrCreateInternalAsync(key, getData, expiry);
        }

        private async Task<T> GetOrCreateInternalAsync<T>(string key, Func<Task<T>> getData, TimeSpan? expiry)
        {
            EnsureKey(key);

            var redisKey = GetKey(key);
            IRedisDatabase? database;
            RedisValue rawValue;

            try
            {
                database = await _redisManage.GetDatabaseAsync();
                rawValue = await database.StringGetAsync(redisKey);

                if (!rawValue.IsNull && TryReadCacheValue(rawValue, out T? cachedValue))
                {
                    return cachedValue!;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存GetOrCreate失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return await getData();
            }

            _logger.LogDebug("redis读取为空，开始执行查询操作：key:{Key}", key);
            var value = await getData();

            try
            {
                if (ShouldCacheValue(value))
                {
                    await database.TryFillAsync(redisKey, rawValue, JsonConvert.SerializeObject(value), expiry);
                }
                else
                {
                    _logger.LogInformation("{Reason}，不存储到Redis：key:{Key}", GetSkipCacheReason(value), key);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存GetOrCreate写入失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
            }

            return value;
        }

        public async Task<bool> SetAsync(string key, string value, TimeSpan? expiry = null)
        {
            EnsureKey(key);

            try
            {
                if (!ShouldCacheValue(value))
                {
                    return false;
                }

                return await (await _redisManage.GetDatabaseAsync()).StringSetAsync(GetKey(key), EncodeString(value), expiry);
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存写入失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return false;
            }
        }

        public async Task<bool> SetAsync<T>(string key, T value, TimeSpan? expiry = null)
        {
            EnsureKey(key);

            try
            {
                if (!ShouldCacheValue(value))
                {
                    return false;
                }

                return await (await _redisManage.GetDatabaseAsync()).StringSetAsync(GetKey(key), JsonConvert.SerializeObject(value), expiry);
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存写入失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return false;
            }
        }

        public async Task<bool> RemoveAsync(string key)
        {
            EnsureKey(key);

            try
            {
                return await (await _redisManage.GetDatabaseAsync()).KeyDeleteAsync(GetKey(key));
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存删除失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return false;
            }
        }

        public async Task<int> RemoveAsync(IEnumerable<string> keys)
        {
            if (keys == null)
            {
                throw new ArgumentNullException(nameof(keys));
            }

            try
            {
                var redisKeys = keys
                    .Where(key => !string.IsNullOrWhiteSpace(key))
                    .Select(GetKey)
                    .Distinct(StringComparer.Ordinal)
                    .Select(key => (RedisKey)key)
                    .ToArray();

                if (redisKeys.Length == 0)
                {
                    return 0;
                }

                var deletedCount = await (await _redisManage.GetDatabaseAsync()).KeyDeleteAsync(redisKeys);
                _logger.LogInformation("批量删除完成，成功删除 {DeletedCount} 个key，总共 {TotalCount} 个key",
                    deletedCount, redisKeys.Length);
                return (int)deletedCount;
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存批量删除失败 异常类型:{ErrorType}", ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return 0;
            }
        }

        public async Task<bool> RemoveMatchKeyAsync(string prefixMatchStr)
        {
            EnsureKey(prefixMatchStr, nameof(prefixMatchStr));

            try
            {
                var matchedKeys = await SearchRedisKeys(GetScanPattern(prefixMatchStr));
                if (matchedKeys.Length == 0)
                {
                    return true;
                }

                await (await _redisManage.GetDatabaseAsync()).KeyDeleteAsync(matchedKeys);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError("根据前缀匹配符批量删除Key异常，异常类型：{ErrorType}", ex.GetType().Name);
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return false;
            }
        }

        public async Task<bool> ExpireAsync(string key, TimeSpan expire)
        {
            EnsureKey(key);

            try
            {
                return await (await _redisManage.GetDatabaseAsync()).KeyExpireAsync(GetKey(key), expire);
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存过期时间设置失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return false;
            }
        }

        public async Task<bool> ExistAsync(string key)
        {
            EnsureKey(key);

            try
            {
                return await (await _redisManage.GetDatabaseAsync()).KeyExistsAsync(GetKey(key));
            }
            catch (Exception ex)
            {
                _logger.LogError("redis缓存存在性检查失败 key:{Key} 异常类型:{ErrorType}", key, ex.GetErrorType());
                if (_redisConfig.FailThrowException)
                {
                    throw;
                }
                return false;
            }
        }

        public async Task<long> IncrementAsync(string key, long value = 1)
        {
            EnsureKey(key);

            try
            {
                var database = await _redisManage.GetDatabaseAsync();
                return await database.StringIncrementAsync(GetKey(key), value);
            }
            catch (Exception ex)
            {
                // 计数错误不可降级：返回假值会破坏限流、序号等依赖计数正确性的场景，故不受 FailThrowException 影响，始终抛出。
                _logger.LogError("redis自增失败 key:{Key} value:{Value} 异常类型:{ErrorType}", key, value, ex.GetErrorType());
                throw;
            }
        }

        public Task<long> DecrementAsync(string key, long value = 1)
        {
            return IncrementAsync(key, checked(-value));
        }

        private async Task<RedisKey[]> SearchRedisKeys(string prefixMatchStr)
        {
            var keys = new HashSet<RedisKey>();

            try
            {
                ulong nextCursor = 0;
                do
                {
                    var scanResult = await (await _redisManage.GetDatabaseAsync()).ScanAsync(nextCursor, prefixMatchStr, 1000);
                    nextCursor = scanResult.Cursor;
                    keys.UnionWith(scanResult.Keys ?? Array.Empty<RedisKey>());
                } while (nextCursor != 0);

                return keys.ToArray();
            }
            catch (Exception ex)
            {
                _logger.LogError("SCAN命令执行异常，前缀匹配符:{PrefixMatchStr} 异常类型:{ErrorType}",
                    prefixMatchStr, ex.GetErrorType());
                throw;
            }
        }

        private string GetKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return key;
            }

            if (string.IsNullOrWhiteSpace(_redisConfig.KeyPrefix))
            {
                return key;
            }

            var fullPrefix = _redisConfig.KeyPrefix + ":";
            return key.StartsWith(fullPrefix, StringComparison.Ordinal) ? key : fullPrefix + key;
        }

        private string GetScanPattern(string pattern)
        {
            if (string.IsNullOrWhiteSpace(_redisConfig.KeyPrefix))
            {
                return pattern;
            }

            // 仅调用方提供的匹配部分允许通配符，配置前缀始终按字面匹配。
            var prefix = _redisConfig.KeyPrefix + ":";
            var suffix = GetKey(pattern)[prefix.Length..];
            return prefix.Replace("\\", "\\\\").Replace("*", "\\*").Replace("?", "\\?")
                         .Replace("[", "\\[").Replace("]", "\\]") + suffix;
        }

        private static bool IsQuoted(string text) =>
            text.Length >= 2 && text[0] == '"' && text[^1] == '"';

        private static string EncodeString(string text)
        {
            // 非泛型重载保留原文。两端带引号时再编码一次，避免与泛型写入的 JSON 字符串混淆。
            return IsQuoted(text) ? JsonConvert.SerializeObject(text) : text;
        }

        private static string DecodeString(string text)
        {
            if (!IsQuoted(text))
            {
                return text;
            }

            try
            {
                return JsonConvert.DeserializeObject<string>(text) ?? text;
            }
            catch (JsonException)
            {
                // 旧版非泛型写入允许任意原文，包括不是合法 JSON 的带引号文本。
                return text;
            }
        }

        private bool TryReadCacheValue<T>(RedisValue raw, out T? value)
        {
            if (typeof(T) == typeof(string))
            {
                value = (T)(object)DecodeString(raw.ToString());
                return true;
            }

            return TryGetObject(raw, out value);
        }

        private bool TryGetObject<T>(string? str, out T? value)
        {
            if (string.IsNullOrWhiteSpace(str))
            {
                value = default;
                return false;
            }

            try
            {
                value = JsonConvert.DeserializeObject<T>(str);
                return value != null || typeof(T).IsValueType;
            }
            catch (Exception ex)
            {
                _logger.LogError("JSON反序列化失败，目标类型：{TypeName}，数据长度：{DataLength}，异常类型：{ErrorType}",
                    typeof(T).Name, str.Length, ex.GetType().Name);
                value = default;
                return false;
            }
        }

        private static void EnsureKey(string key, string paramName = "key")
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentNullException(paramName);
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

            return _redisConfig.CacheEmptyCollections || !IsEmptyCollectionOrString(value);
        }

        private string GetSkipCacheReason<T>(T value)
        {
            if (value == null)
            {
                return "查询结果为空";
            }

            if (!_redisConfig.CacheEmptyCollections && IsEmptyCollectionOrString(value))
            {
                return "查询结果为空集合/空字符串且配置不缓存";
            }

            return "其他原因";
        }

        #region 发布/订阅

        public async Task<long> PublishAsync<T>(string channel, T message)
        {
            EnsureKey(channel, nameof(channel));

            if (message == null)
            {
                _logger.LogWarning("发布消息失败，消息为空，频道：{Channel}", channel);
                return 0;
            }

            try
            {
                var jsonMessage = JsonConvert.SerializeObject(message);
                if (string.IsNullOrWhiteSpace(jsonMessage))
                {
                    _logger.LogWarning("发布消息失败，消息序列化为空，频道：{Channel}", channel);
                    return 0;
                }

                var result = await (await _redisManage.GetSubscriberAsync()).PublishAsync(RedisChannel.Literal(channel), jsonMessage);
                _logger.LogDebug("发布消息成功，频道：{Channel}，订阅者数量：{SubscriberCount}", channel, result);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError("发布消息失败，频道：{Channel}，异常类型：{ErrorType}", channel, ex.GetErrorType());
                throw;
            }
        }

        public Task<Guid> SubscribeAsync<T>(string channel, Action<T> handler, CancellationToken cancellationToken = default)
        {
            EnsureKey(channel, nameof(channel));
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            return SubscribeCoreAsync<T>(
                subscriptionKey: GetLiteralSubscriptionKey(channel),
                redisChannel: RedisChannel.Literal(channel),
                handler: (actualChannel, message) => handler(message),
                cancellationToken: cancellationToken);
        }

        public Task UnsubscribeAsync(string channel, Guid subscriptionId)
        {
            EnsureKey(channel, nameof(channel));
            return RemoveSubscriberAsync(GetLiteralSubscriptionKey(channel), RedisChannel.Literal(channel), subscriptionId, throwOnError: true);
        }

        public Task UnsubscribeAllAsync(string channel)
        {
            EnsureKey(channel, nameof(channel));
            return UnsubscribeAllCoreAsync(GetLiteralSubscriptionKey(channel), RedisChannel.Literal(channel), throwOnError: true);
        }

        public Task<Guid> SubscribePatternAsync<T>(string pattern,
                                                   Action<string, T> handler,
                                                   CancellationToken cancellationToken = default)
        {
            EnsureKey(pattern, nameof(pattern));
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            return SubscribeCoreAsync<T>(
                subscriptionKey: GetPatternSubscriptionKey(pattern),
                redisChannel: RedisChannel.Pattern(pattern),
                handler: (actualChannel, message) => handler(actualChannel, message),
                cancellationToken: cancellationToken);
        }

        public Task UnsubscribePatternAsync(string pattern, Guid subscriptionId)
        {
            EnsureKey(pattern, nameof(pattern));
            return RemoveSubscriberAsync(GetPatternSubscriptionKey(pattern),
                RedisChannel.Pattern(pattern),
                subscriptionId,
                throwOnError: true);
        }

        public Task UnsubscribePatternAllAsync(string pattern)
        {
            EnsureKey(pattern, nameof(pattern));
            return UnsubscribeAllCoreAsync(GetPatternSubscriptionKey(pattern),
                RedisChannel.Pattern(pattern),
                throwOnError: true);
        }

        private async Task<Guid> SubscribeCoreAsync<T>(string subscriptionKey,
                                                       RedisChannel redisChannel,
                                                       Action<string, T> handler,
                                                       CancellationToken cancellationToken)
        {
            try
            {
                while (true)
                {
                    var subscription = await GetOrCreateSubscriptionAsync(subscriptionKey, redisChannel);
                    var subscriptionId = Guid.NewGuid();
                    var subscriberInfo = new SubscriberInfo
                    {
                        Id = subscriptionId,
                        Handler = (actualChannel, value) =>
                        {
                            if (TryGetObject(value, out T? message))
                            {
                                handler(actualChannel.ToString(), message!);
                            }
                        },
                        CancellationToken = cancellationToken
                    };

                    if (!subscription.TryAddSubscriber(subscriberInfo))
                    {
                        subscriberInfo.Dispose();
                        continue;
                    }

                    if (cancellationToken.CanBeCanceled)
                    {
                        var registration = cancellationToken.Register(static state =>
                        {
                            var registrationState = (SubscriptionCancellationState)state!;
                            registrationState.Provider.RemoveSubscriberSafe(
                                registrationState.SubscriptionKey,
                                registrationState.RedisChannel,
                                registrationState.SubscriptionId);
                        }, new SubscriptionCancellationState(this, subscriptionKey, redisChannel, subscriptionId));

                        subscriberInfo.SetCancellationRegistration(registration);
                    }

                    _logger.LogInformation("添加订阅者，频道：{Channel}，订阅者ID：{SubscriberId}，当前订阅者数量：{Count}",
                        subscriptionKey, subscriptionId, subscription.SubscriberCount);
                    return subscriptionId;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("订阅频道失败，频道：{Channel}，异常类型：{ErrorType}", subscriptionKey, ex.GetErrorType());
                throw;
            }
        }

        private async Task<ChannelSubscription> GetOrCreateSubscriptionAsync(string subscriptionKey, RedisChannel redisChannel)
        {
            while (true)
            {
                if (_activeSubscriptions.TryGetValue(subscriptionKey, out var existingSubscription))
                {
                    if (existingSubscription.IsClosing)
                    {
                        // 按键值对移除，避免误删并发新建的同名订阅
                        _activeSubscriptions.TryRemove(
                            new KeyValuePair<string, ChannelSubscription>(subscriptionKey, existingSubscription));
                        continue;
                    }

                    // 等待底层 Redis 订阅真正建立完成。若首个调用方初始化失败，
                    // 这里会抛出异常，由上层捕获；循环回到 TryGetValue 时该对象已被清理，可重新创建。
                    await existingSubscription.Initialization.ConfigureAwait(false);
                    return existingSubscription;
                }

                var createdSubscription = new ChannelSubscription(subscriptionKey, new CancellationTokenSource());
                if (!_activeSubscriptions.TryAdd(subscriptionKey, createdSubscription))
                {
                    createdSubscription.Dispose();
                    continue;
                }

                try
                {
                    var subscriber = await _redisManage.GetSubscriberAsync();
                    Action<RedisChannel, RedisValue> redisHandler = (channel, value) =>
                    {
                        if (createdSubscription.IsClosing || createdSubscription.CancellationTokenSource.IsCancellationRequested)
                        {
                            return;
                        }

                        createdSubscription.Broadcast(channel, value, _logger);
                    };

                    createdSubscription.RedisHandler = redisHandler;
                    subscriber.Subscribe(redisChannel, redisHandler);

                    createdSubscription.CompleteInitialization();
                    _logger.LogInformation("创建新订阅，频道：{Channel}", subscriptionKey);
                    return createdSubscription;
                }
                catch (Exception ex)
                {
                    createdSubscription.FailInitialization(ex);
                    _activeSubscriptions.TryRemove(
                        new KeyValuePair<string, ChannelSubscription>(subscriptionKey, createdSubscription));
                    if (createdSubscription.TryBeginClose())
                    {
                        createdSubscription.CancellationTokenSource.Cancel();
                        createdSubscription.Dispose();
                    }
                    throw;
                }
            }
        }

        private async Task RemoveSubscriberAsync(string subscriptionKey,
                                           RedisChannel redisChannel,
                                           Guid subscriberId,
                                           bool throwOnError)
        {
            try
            {
                if (!_activeSubscriptions.TryGetValue(subscriptionKey, out var subscription))
                {
                    _logger.LogWarning("尝试移除订阅者失败，频道 {Channel} 不存在或已被移除", subscriptionKey);
                    return;
                }

                if (!subscription.RemoveSubscriber(subscriberId, out var removedSubscriber, out var remainingCount))
                {
                    _logger.LogWarning("尝试移除订阅者失败，频道 {Channel} 中不存在订阅者 {SubscriberId}",
                        subscriptionKey, subscriberId);
                    return;
                }

                removedSubscriber!.Dispose();
                _logger.LogInformation("移除订阅者，频道：{Channel}，订阅者ID：{SubscriberId}，剩余订阅者数量：{Count}",
                    subscriptionKey, subscriberId, remainingCount);

                // TryBeginCloseIfEmpty 与 TryAddSubscriber 互斥：若此刻有并发新增成功，这里拿不到关闭权，订阅继续存活。
                if (remainingCount == 0 && subscription.TryBeginCloseIfEmpty())
                {
                    await CloseSubscriptionAsync(subscriptionKey, redisChannel, subscription);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("移除订阅者失败，频道：{Channel}，异常类型：{ErrorType}",
                    subscriptionKey, ex.GetErrorType());

                if (throwOnError)
                {
                    throw;
                }
            }
        }

        private async Task UnsubscribeAllCoreAsync(string subscriptionKey, RedisChannel redisChannel, bool throwOnError)
        {
            try
            {
                if (!_activeSubscriptions.TryGetValue(subscriptionKey, out var subscription))
                {
                    return;
                }

                if (!subscription.TryBeginClose())
                {
                    // 已有其他线程在关闭该订阅
                    return;
                }

                await CloseSubscriptionAsync(subscriptionKey, redisChannel, subscription);
                _logger.LogInformation("取消订阅成功：{Channel}", subscriptionKey);
            }
            catch (Exception ex)
            {
                _logger.LogError("取消订阅失败，频道：{Channel}，异常类型：{ErrorType}",
                    subscriptionKey, ex.GetErrorType());

                if (throwOnError)
                {
                    throw;
                }
            }
        }

        /// <summary>
        /// 关闭订阅并释放资源。调用方必须先通过 TryBeginClose/TryBeginCloseIfEmpty 取得关闭权。
        /// </summary>
        private async Task CloseSubscriptionAsync(string subscriptionKey, RedisChannel redisChannel, ChannelSubscription subscription)
        {
            try
            {
                // 按键值对移除，避免误删并发新建的同名订阅
                _activeSubscriptions.TryRemove(
                    new KeyValuePair<string, ChannelSubscription>(subscriptionKey, subscription));

                foreach (var subscriber in subscription.RemoveAllSubscribers())
                {
                    subscriber.Dispose();
                }

                subscription.CancellationTokenSource.Cancel();
                // 强制退订可早于底层 Subscribe 完成，必须等处理器安装后再精确移除。
                await subscription.Initialization.ConfigureAwait(false);
                var redisSubscriber = await _redisManage.GetSubscriberAsync();
                // 按 handler 精确退订：同频道若已有新建订阅，其处理器不受影响
                redisSubscriber.Unsubscribe(redisChannel, subscription.RedisHandler);
                _logger.LogInformation("频道 {Channel} 没有订阅者了，已取消 Redis 订阅", subscriptionKey);
            }
            finally
            {
                subscription.Dispose();
            }
        }

        private void RemoveSubscriberSafe(string subscriptionKey, RedisChannel redisChannel, Guid subscriptionId)
        {
            _ = RemoveSubscriberAsync(subscriptionKey, redisChannel, subscriptionId, throwOnError: false);
        }

        private static string GetLiteralSubscriptionKey(string channel) => $"literal:{channel}";

        private static string GetPatternSubscriptionKey(string pattern)
        {
            return $"pattern:{pattern}";
        }

        private sealed record SubscriptionCancellationState(
            RedisProvider Provider,
            string SubscriptionKey,
            RedisChannel RedisChannel,
            Guid SubscriptionId);

        #endregion
    }
}
