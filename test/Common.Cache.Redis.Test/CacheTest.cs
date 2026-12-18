using Azrng.Cache.Core;
using Common.Cache.Redis.Test.Model;
using Xunit.Abstractions;

namespace Common.Cache.Redis.Test;

public class CacheTest
{
    private readonly ICacheProvider _cacheProvider;
    private readonly ITestOutputHelper _testOutputHelper;

    public CacheTest(ICacheProvider cacheProvider, ITestOutputHelper testOutputHelper)
    {
        _cacheProvider = cacheProvider;
        _testOutputHelper = testOutputHelper;
    }

    [RedisIntegrationFact]
    public async Task GetOrCreate_DoesNotOverwriteConcurrentSet()
    {
        foreach (var invalid in new[] { false, true })
        {
            var key = Guid.NewGuid().ToString("N");
            var ttl = TimeSpan.FromMinutes(1);
            try
            {
                if (invalid)
                    await _cacheProvider.SetAsync(key, "invalid", ttl);

                var result = await _cacheProvider.GetOrCreateAsync<int>(key, async () =>
                {
                    await _cacheProvider.SetAsync(key, 22, ttl);
                    return 11;
                }, ttl);
                Assert.Equal(11, result);
                Assert.Equal(22, await _cacheProvider.GetAsync<int>(key));
            }
            finally
            {
                await _cacheProvider.RemoveAsync(key);
            }
        }
    }

    [RedisIntegrationFact]
    public async Task GetOrCreate_ReplacesUnchangedInvalidValue()
    {
        var key = Guid.NewGuid().ToString("N");
        var ttl = TimeSpan.FromMinutes(1);
        try
        {
            await _cacheProvider.SetAsync(key, "invalid", ttl);
            await _cacheProvider.GetOrCreateAsync(key, () => 11, ttl);
            Assert.Equal(11, await _cacheProvider.GetAsync<int>(key));
        }
        finally
        {
            await _cacheProvider.RemoveAsync(key);
        }
    }

    /// <summary>
    /// 获取字符然后设置字符串最后删除字符串
    /// </summary>
    [RedisIntegrationFact]
    public async Task GetStringAndSet_ReturnOk()
    {
        var key = Guid.NewGuid().ToString("N");
        var result = await _cacheProvider.GetAsync(key);
        Assert.Null(result);

        var value = "result";
        await _cacheProvider.SetAsync(key, value);
        var result2 = await _cacheProvider.GetAsync(key);
        Assert.NotNull(result2);
        Assert.Equal(value, result2);

        await _cacheProvider.RemoveAsync(key);
        var result3 = await _cacheProvider.GetAsync(key);
        Assert.Null(result3);
    }

    /// <summary>
    /// 测试缓存时间
    /// </summary>
    [RedisIntegrationFact]
    public async Task Exist_ReturnOk()
    {
        var key = Guid.NewGuid().ToString("N");
        await _cacheProvider.SetAsync(key, "default", TimeSpan.FromSeconds(2));
        var result = await _cacheProvider.ExistAsync(key);
        Assert.True(result);

        await Task.Delay(2 * 2000);

        result = await _cacheProvider.ExistAsync(key);
        Assert.False(result);
    }

    [RedisIntegrationFact]
    public async Task RemoveMatchKey_EscapesOnlyConfiguredPrefix()
    {
        var prefix = Guid.NewGuid().ToString("N");
        var options = Microsoft.Extensions.Options.Options.Create(new RedisCacheOptions
        {
            ConnectionString = Environment.GetEnvironmentVariable(RedisIntegrationFactAttribute.ConnectionStringEnvName)
                ?? throw new InvalidOperationException(),
            KeyPrefix = prefix + "*"
        });
        await using var manager = new RedisManage(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<RedisManage>.Instance, options);
        var provider = new RedisProvider(options, manager,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<RedisProvider>.Instance);
        var db = await manager.GetDatabaseAsync();
        var otherKey = prefix + "2:item:1";
        await db.StringSetAsync(otherKey, "other", TimeSpan.FromMinutes(1));
        await provider.SetAsync("item:1", "mine", TimeSpan.FromMinutes(1));
        Assert.True(await provider.RemoveMatchKeyAsync("item:*"));
        Assert.False(await provider.ExistAsync("item:1"));
        Assert.True(await db.KeyExistsAsync(otherKey));
    }

    [RedisIntegrationFact]
    public async Task Get_Int()
    {
        var key = Guid.NewGuid().ToString("N");

        await _cacheProvider.SetAsync(key, 123456, TimeSpan.FromSeconds(2));
        var result = await _cacheProvider.GetAsync<int>(key);
        Assert.Equal(123456, result);

        await Task.Delay(2 * 2000);

        result = await _cacheProvider.GetAsync<int>(key);
        Assert.Equal(0, result);
    }

    [RedisIntegrationFact]
    public async Task Get_Object()
    {
        var key = Guid.NewGuid().ToString("N");

        await _cacheProvider.SetAsync(key, new UserInfo("张三", 1), TimeSpan.FromSeconds(2));
        var result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.NotNull(result);

        Assert.Equal("张三", result.UserName);

        await Task.Delay(2 * 2000);
        result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.Null(result);
    }

    /// <summary>
    /// 测试没有重置过期时间
    /// </summary>
    [RedisIntegrationFact]
    public async Task GetOrCreate_NotResetExpiryTime_Test()
    {
        var key = Guid.NewGuid().ToString("N");
        var isExist = await _cacheProvider.ExistAsync(key);
        Assert.False(isExist);

        var result = await _cacheProvider.GetOrCreateAsync(key, () => new UserInfo("王五", 2),
            TimeSpan.FromSeconds(5));
        Assert.NotNull(result);
        Assert.Equal("王五", result.UserName);

        await Task.Delay(2 * 1000);

        var result2 = await _cacheProvider.GetOrCreateAsync(key, () => new UserInfo("王五2", 2),
            TimeSpan.FromSeconds(5));
        Assert.Equal("王五", result2.UserName);

        await Task.Delay(4 * 1000);
        result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.Null(result);
    }

    /// <summary>
    /// 测试默认没有 然后存储然后 到点过期
    /// </summary>
    [RedisIntegrationFact]
    public async Task GetOrCreate_Async_ObjectAsync()
    {
        var key = Guid.NewGuid().ToString("N");
        var isExist = await _cacheProvider.ExistAsync(key);
        Assert.False(isExist);

        var result = await _cacheProvider.GetOrCreateAsync(key, () => Task.FromResult(new UserInfo("王五", 2)),
            TimeSpan.FromSeconds(2));

        Assert.NotNull(result);

        Assert.Equal("王五", result.UserName);

        await Task.Delay(2 * 2000);
        result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.Null(result);
    }

    /// <summary>
    /// 测试获取数据异常
    /// </summary>
    [RedisIntegrationFact]
    public async Task GetOrCreate_Async_ExceptionAsync()
    {
        var key = Guid.NewGuid().ToString("N");
        var isExist = await _cacheProvider.ExistAsync(key);
        Assert.False(isExist);

        try
        {
            var result = await _cacheProvider.GetOrCreateAsync(key, async () =>
            {
                await Task.Delay(100);
                string? aa = null;
                return aa!.ToString();
            }, TimeSpan.FromSeconds(2));
        }
        catch (Exception e)
        {
            _testOutputHelper.WriteLine(e.ToString());
        }
    }

    /// <summary>
    /// 测试获取数据返回null
    /// </summary>
    [RedisIntegrationFact]
    public async Task GetOrCreate_Async_NullAsync()
    {
        var key = Guid.NewGuid().ToString("N");
        var isExist = await _cacheProvider.ExistAsync(key);
        Assert.False(isExist);

        var result = await _cacheProvider.GetOrCreateAsync(key, async () =>
            {
                await Task.Delay(100);
                UserInfo? aa = null;
                return aa;
            },
            TimeSpan.FromSeconds(2));

        Assert.Null(result);
    }

    /// <summary>
    /// 测试没有重置过期时间
    /// </summary>
    [RedisIntegrationFact]
    public async Task GetOrCreate_Async_NotResetExpiryTime_Test()
    {
        var key = Guid.NewGuid().ToString("N");
        var isExist = await _cacheProvider.ExistAsync(key);
        Assert.False(isExist);

        var result = await _cacheProvider.GetOrCreateAsync(key, () => Task.FromResult(new UserInfo("王五", 2)),
            TimeSpan.FromSeconds(5));
        Assert.NotNull(result);
        Assert.Equal("王五", result.UserName);

        await Task.Delay(2 * 1000);

        var result2 = await _cacheProvider.GetOrCreateAsync(key, () => Task.FromResult(new UserInfo("王五2", 2)),
            TimeSpan.FromSeconds(5));
        Assert.Equal("王五", result2.UserName);

        await Task.Delay(4 * 1000);
        result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.Null(result);
    }

    [RedisIntegrationFact]
    public async Task Remove_Async()
    {
        var key = Guid.NewGuid().ToString("N");
        await _cacheProvider.SetAsync(key, new UserInfo("张三", 1), TimeSpan.FromSeconds(2));

        var result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.NotNull(result);

        Assert.Equal("张三", result.UserName);

        await _cacheProvider.RemoveAsync(key);
        result = await _cacheProvider.GetAsync<UserInfo>(key);
        Assert.Null(result);
    }

    [RedisIntegrationFact]
    public async Task RemoveMany_Async()
    {
        var key1 = Guid.NewGuid().ToString("N");
        await _cacheProvider.SetAsync(key1, new UserInfo("张三", 1), TimeSpan.FromSeconds(2));

        var key2 = Guid.NewGuid().ToString("N");
        await _cacheProvider.SetAsync(key2, new UserInfo("张三", 1), TimeSpan.FromSeconds(2));

        await _cacheProvider.RemoveAsync(new List<string> { key1, key2 });

        var existKey1 = await _cacheProvider.ExistAsync(key1);
        Assert.False(existKey1);

        var existKey2 = await _cacheProvider.ExistAsync(key2);
        Assert.False(existKey2);
    }
}
