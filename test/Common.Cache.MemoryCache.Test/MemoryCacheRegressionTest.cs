using Azrng.Cache.Core;
using Azrng.Cache.MemoryCache;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Common.Cache.MemoryCache.Test;

public class MemoryCacheRegressionTest
{
    [Fact]
    public void Eviction_OnlyRemovesItsOwnRegistration()
    {
        var keys = new MemoryCacheKeyManager();
        var original = new MemoryCacheKeyManager.KeyRegistration(null);
        var replacement = new MemoryCacheKeyManager.KeyRegistration(null);
        keys.TrackKey("item", original);
        keys.TrackKey("item", replacement);
        keys.UntrackKey("item", original);
        Assert.Same(replacement, keys.GetRegistration("item"));

        // 即使驱逐回调先于写入返回，已驱逐的条目也不能再次被跟踪。
        keys.UntrackKey("item", replacement);
        keys.TrackKey("item", replacement);
        Assert.Empty(keys.GetAllKeys());
    }

    [Fact]
    public void Registration_WorksWithoutHostLogging()
    {
        using var services = new ServiceCollection().AddMemoryCacheStore().BuildServiceProvider();
        Assert.Same(services.GetRequiredService<ICacheProvider>(), services.GetRequiredService<IMemoryCacheProvider>());
    }

    [Fact]
    public async Task GetOrCreate_DoesNotOverwriteConcurrentSet()
    {
        using var cache = new PausedCache();
        var provider = CreateProvider(cache);
        var source = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loading = provider.GetOrCreateAsync<string>("item", () => source.Task);
        await provider.SetAsync("item", "new").WaitAsync(TimeSpan.FromSeconds(5));
        source.SetResult("old");
        Assert.Equal("old", await loading);
        Assert.Equal("new", await provider.GetAsync("item"));
    }

    [Fact]
    public async Task Expire_DoesNotUndoIntegerMigration()
    {
        using var cache = new PausedCache();
        var provider = CreateProvider(cache);
        await provider.SetAsync("count", 10);
        cache.PauseRead = true;
        var expiry = Task.Run(() => provider.ExpireAsync("count", TimeSpan.FromMinutes(1)));
        await cache.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var increment = provider.IncrementAsync("count");
        cache.Resume.Set();
        Assert.True(await expiry);
        Assert.Equal(11, await increment);
        Assert.Equal(11, await provider.GetAsync<int>("count"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Remove_DoesNotUntrackReplacementOrLoseItsExpiry(bool batch)
    {
        using var cache = new PausedCache();
        var keys = new MemoryCacheKeyManager();
        var provider = CreateProvider(cache, keys);
        await provider.SetAsync("count", 1);
        cache.PauseRemove = true;
        var remove = Task.Run(async () =>
        {
            if (batch)
                await provider.RemoveAsync(new[] { "count" });
            else
                await provider.RemoveAsync("count");
        });
        await cache.Paused.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var write = provider.SetAsync("count", 10, TimeSpan.FromMinutes(1));
        cache.Resume.Set();
        await remove;
        Assert.True(await write);
        Assert.Contains("count", provider.GetAllKeys());
        var deadline = keys.GetExpiration("count");
        Assert.NotNull(deadline);
        Assert.Equal(11, await provider.IncrementAsync("count"));
        Assert.Equal(deadline, keys.GetExpiration("count"));
    }

    [Theory]
    [InlineData("z\n", "z", true)]
    [InlineData("z\n", "z?", false)]
    [InlineData("z\nx", "z*x", false)]
    public async Task Wildcard_MatchesEntireKeyIncludingNewlines(string key, string pattern, bool retained)
    {
        using var cache = new PausedCache();
        var provider = CreateProvider(cache);
        await provider.SetAsync(key, 2);
        await provider.RemoveMatchKeyAsync(pattern);
        Assert.Equal(retained, await provider.ExistAsync(key));
    }

    private static MemoryCacheProvider CreateProvider(IMemoryCache cache, MemoryCacheKeyManager? keys = null) =>
        new(cache, Options.Create(new Azrng.Cache.MemoryCache.MemoryCacheOptions()),
            NullLogger<MemoryCacheProvider>.Instance, keys ?? new MemoryCacheKeyManager());

    // 在实际读出旧值或移除旧条目后暂停，精确控制第二个操作的进入时机。
    private sealed class PausedCache : IMemoryCache
    {
        private readonly IMemoryCache _inner = new Microsoft.Extensions.Caching.Memory.MemoryCache(
            new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
        public bool PauseRead;
        public bool PauseRemove;
        public TaskCompletionSource<bool> Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Resume { get; } = new();

        public ICacheEntry CreateEntry(object key) => _inner.CreateEntry(key);

        public bool TryGetValue(object key, out object? value)
        {
            var found = _inner.TryGetValue(key, out value);
            if (PauseRead)
            {
                PauseRead = false;
                Pause();
            }
            return found;
        }

        public void Remove(object key)
        {
            _inner.Remove(key);
            if (PauseRemove)
                Pause();
        }

        private void Pause()
        {
            Paused.SetResult(true);
            if (!Resume.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException();
        }

        public void Dispose()
        {
            _inner.Dispose();
            Resume.Dispose();
        }
    }
}
