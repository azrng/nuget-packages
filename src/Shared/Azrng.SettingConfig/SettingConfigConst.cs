using Microsoft.Extensions.Caching.Distributed;

namespace Azrng.SettingConfig;

internal static class SettingConfigConst
{
    // 先取得代号再查库。写操作提交后移除代号，进行中的慢查询只能写入旧代号下的缓存。
    private static string GenerationKey(DashboardOptions options, string key) =>
        $"configkey:{options.DbSchema}:generation:{key}";

    internal static async Task<string> GetValueKeyAsync(IDistributedCache cache, DashboardOptions options, string key)
    {
        var generationKey = GenerationKey(options, key);
        var generation = await cache.GetStringAsync(generationKey);
        if (generation == null)
        {
            generation = Guid.NewGuid().ToString("N");
            await cache.SetStringAsync(generationKey, generation, Expiration(options));
        }

        return "configkey:value:" + generation;
    }

    internal static DistributedCacheEntryOptions Expiration(DashboardOptions options) =>
        new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(options.ConfigCacheTime) };

    internal static Task InvalidateAsync(IDistributedCache cache, DashboardOptions options, string key) =>
        cache.RemoveAsync(GenerationKey(options, key));
}
