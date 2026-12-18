using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace Common.Cache.Redis.Test
{
    public class RedisProviderUnitTest
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task GetOrCreate_ConcurrentWriteWinsOverFactory(bool invalid)
        {
            var provider = CreateProvider(out _, out _);
            if (invalid)
                await provider.SetAsync("item", "invalid");

            var result = await provider.GetOrCreateAsync<int>("item", async () =>
            {
                await provider.SetAsync("item", 22);
                return 11;
            });
            Assert.Equal(11, result);
            Assert.Equal(22, await provider.GetAsync<int>("item"));
        }

        [Fact]
        public async Task UnsubscribeAll_DuringInitialization_DoesNotLeakHandler()
        {
            var provider = CreateProvider(out _, out var subscriber);
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var resume = new ManualResetEventSlim();
            subscriber.BeforeSubscribe = () =>
            {
                started.TrySetResult(true);
                if (!resume.Wait(TimeSpan.FromSeconds(5)))
                    throw new TimeoutException();
            };

            // 退订时底层尚未安装处理器，初始化完成后必须精确清理旧处理器。
            var first = Task.Run(() => provider.SubscribeAsync<int>("channel", _ => { }));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var close = provider.UnsubscribeAllAsync("channel");
            resume.Set();
            var id = await first.WaitAsync(TimeSpan.FromSeconds(5));
            await close.WaitAsync(TimeSpan.FromSeconds(5));
            await provider.UnsubscribeAsync("channel", id);
            Assert.Equal(0, await provider.PublishAsync("channel", 42));
        }

        [Fact]
        public async Task GetOrCreateAsync_CachesDefaultValue()
        {
            var provider = CreateProvider(out _, out _);
            var loadCount = 0;

            var firstResult = await provider.GetOrCreateAsync("counter", () =>
            {
                loadCount++;
                return 0;
            }, TimeSpan.FromMinutes(1));

            var secondResult = await provider.GetOrCreateAsync("counter", () =>
            {
                loadCount++;
                return 1;
            }, TimeSpan.FromMinutes(1));

            Assert.Equal(0, firstResult);
            Assert.Equal(0, secondResult);
            Assert.Equal(1, loadCount);
        }

        [Fact]
        public async Task RemoveMatchKeyAsync_UsesPrefixedPattern()
        {
            var provider = CreateProvider(out var database, out _, new RedisCacheOptions
            {
                ConnectionString = "localhost:6379,DefaultDatabase=0",
                KeyPrefix = "tenant",
                CacheEmptyCollections = false
            });

            await provider.SetAsync("user_1", "v1");
            await provider.SetAsync("user_2", "v2");

            var removed = await provider.RemoveMatchKeyAsync("user_*");

            Assert.True(removed);
            Assert.Single(database.ScanCalls);
            Assert.Equal("tenant:user_*", database.ScanCalls[0].Pattern);
            Assert.False(await provider.ExistAsync("user_1"));
            Assert.False(await provider.ExistAsync("user_2"));
        }

        [Fact]
        public async Task GetAsync_WhenRedisFails_Throws()
        {
            var provider = CreateProvider(out var database, out _);
            database.StringGetException = new InvalidOperationException("boom");

            await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetAsync("broken"));
        }

        [Fact]
        public async Task GetOrCreateAsync_WhenFactoryThrows_DoesNotTreatAsCacheFailureOrCallTwice()
        {
            var provider = CreateProvider(out _, out _, new RedisCacheOptions
            {
                ConnectionString = "localhost:6379,DefaultDatabase=0",
                KeyPrefix = "default",
                CacheEmptyCollections = false,
                InitErrorIntervalSecond = 0,
                FailThrowException = false
            });
            var loadCount = 0;
            var factoryException = new InvalidOperationException("factory boom");

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider.GetOrCreateAsync<string>("factory-error", () =>
                {
                    loadCount++;
                    return Task.FromException<string>(factoryException);
                }));

            Assert.Same(factoryException, thrown);
            Assert.Equal(1, loadCount);
        }

        [Fact]
        public async Task RemoveMatchKeyAsync_WhenScanFailsAndFailThrowExceptionFalse_ReturnsFalse()
        {
            var provider = CreateProvider(out var database, out _, new RedisCacheOptions
            {
                ConnectionString = "localhost:6379,DefaultDatabase=0",
                KeyPrefix = "default",
                CacheEmptyCollections = false,
                InitErrorIntervalSecond = 0,
                FailThrowException = false
            });
            database.ScanException = new InvalidOperationException("scan failed");

            var removed = await provider.RemoveMatchKeyAsync("user_*");

            Assert.False(removed);
        }

        [Fact]
        public async Task IncrementAsync_CreatesFromZero_AndAppliesPrefixedKey()
        {
            var provider = CreateProvider(out var database, out _);

            var first = await provider.IncrementAsync("counter:incr");
            var second = await provider.IncrementAsync("counter:incr", 5);
            var third = await provider.DecrementAsync("counter:incr", 2);

            Assert.Equal(1, first);
            Assert.Equal(6, second);
            Assert.Equal(4, third);

            // 计数器 key 与其他缓存 key 一样走 KeyPrefix
            var raw = await database.StringGetAsync((RedisKey)"default:counter:incr");
            Assert.Equal("4", raw.ToString());
        }

        [Fact]
        public async Task IncrementAsync_OnNonIntegerValue_ThrowsEvenWhenFailThrowExceptionDisabled()
        {
            var provider = CreateProvider(out _, out _, new RedisCacheOptions
            {
                ConnectionString = "localhost:6379,DefaultDatabase=0",
                KeyPrefix = "default",
                CacheEmptyCollections = false,
                InitErrorIntervalSecond = 0,
                FailThrowException = false
            });

            await provider.SetAsync("counter:bad", "not-a-number");

            // 计数错误不可降级：即使 FailThrowException=false 也应抛出
            await Assert.ThrowsAsync<RedisServerException>(() => provider.IncrementAsync("counter:bad"));
        }

        [Fact]
        public async Task SubscribeAsync_AllowsDefaultValuePayloads_AndOnlyUnsubscribesOnce()
        {
            var provider = CreateProvider(out _, out var subscriber);
            var channel = "test:channel";
            var receivedMessages = new ConcurrentQueue<bool>();

            var subscriptionId1 = await provider.SubscribeAsync<bool>(channel, value => receivedMessages.Enqueue(value));
            var subscriptionId2 = await provider.SubscribeAsync<bool>(channel, value => receivedMessages.Enqueue(value));

            var publishCount = await provider.PublishAsync(channel, false);
            await Task.WhenAll(
                provider.UnsubscribeAsync(channel, subscriptionId1),
                provider.UnsubscribeAsync(channel, subscriptionId2));

            Assert.Equal(1, publishCount);
            Assert.Equal(2, receivedMessages.Count);
            Assert.All(receivedMessages, value => Assert.False(value));
            Assert.Equal(1, subscriber.UnsubscribedChannels.Count(name => name == channel));
        }

        [Theory]
        [InlineData("hello")]
        [InlineData("null")]
        [InlineData("  ")]
        [InlineData("")]
        [InlineData("\"hello\"")]
        public async Task StringCache_AllOverloadsRoundTrip(string value)
        {
            var provider = CreateProvider(out _, out _, new RedisCacheOptions());
            await provider.SetAsync("raw", value);
            Assert.Equal(value, await provider.GetAsync<string>("raw"));
            Assert.Equal(value, await provider.GetOrCreateAsync("raw", () => "miss"));
            await provider.SetAsync<string>("typed", value);
            Assert.Equal(value, await provider.GetAsync("typed"));
            await provider.GetOrCreateAsync("created", () => value);
            Assert.Equal(value, await provider.GetAsync("created"));
        }

        [Fact]
        public async Task StringCache_ReadsLegacyJsonStrings()
        {
            var provider = CreateProvider(out var database, out _);
            await database.StringSetAsync("default:legacy", "\"old\\nvalue\"");
            Assert.Equal("old\nvalue", await provider.GetAsync<string>("legacy"));
            await provider.SetAsync<string>("typed", "hello");
            Assert.Equal("\"hello\"", (await database.StringGetAsync("default:typed")).ToString());
            await provider.GetOrCreateAsync("created", () => "hello");
            Assert.Equal("\"hello\"", (await database.StringGetAsync("default:created")).ToString());
        }

        [Fact]
        public async Task LiteralAndPatternSubscriptions_AreIndependent()
        {
            var provider = CreateProvider(out _, out _);
            var messages = new List<string>();
            await provider.SubscribeAsync<string>("pattern:news", value => messages.Add("普通:" + value));
            await provider.SubscribePatternAsync<string>("news", (_, value) => messages.Add("模式:" + value));
            await provider.PublishAsync("news", "A");
            await provider.PublishAsync("pattern:news", "B");
            await provider.UnsubscribePatternAllAsync("news");
            await provider.PublishAsync("pattern:news", "C");
            Assert.Equal(new[] { "模式:A", "普通:B", "普通:C" }, messages);
        }

        [Fact]
        public async Task Decrement_MinValue_DoesNotMutateKey()
        {
            var provider = CreateProvider(out _, out _);
            await Assert.ThrowsAsync<OverflowException>(() => provider.DecrementAsync("counter", long.MinValue));
            Assert.False(await provider.ExistAsync("counter"));
        }

        private static RedisProvider CreateProvider(out FakeRedisDatabase database,
                                                    out FakeRedisSubscriber subscriber,
                                                    RedisCacheOptions? redisConfig = null)
        {
            database = new FakeRedisDatabase();
            subscriber = new FakeRedisSubscriber();
            var configuredDatabase = database;
            var configuredSubscriber = subscriber;
            var effectiveConfig = redisConfig ?? new RedisCacheOptions
            {
                ConnectionString = "localhost:6379,DefaultDatabase=0",
                KeyPrefix = "default",
                CacheEmptyCollections = false,
                InitErrorIntervalSecond = 0
            };

            var redisManage = new RedisManage(
                NullLogger<RedisManage>.Instance,
                Options.Create(effectiveConfig),
                new FakeRedisConnectionFactory(() => new FakeRedisConnection(configuredDatabase, configuredSubscriber)));

            return new RedisProvider(
                Options.Create(effectiveConfig),
                redisManage,
                NullLogger<RedisProvider>.Instance);
        }
    }
}
