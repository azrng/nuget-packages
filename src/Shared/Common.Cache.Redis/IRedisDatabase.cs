using StackExchange.Redis;
using System;
using System.Threading.Tasks;

namespace Common.Cache.Redis
{
    /// <summary>
    /// Redis 数据库操作抽象，仅暴露 Provider 实际使用的命令，便于测试替换。
    /// </summary>
    internal interface IRedisDatabase
    {
        /// <summary>
        /// 读取字符串键的原始值，不执行反序列化。
        /// </summary>
        /// <param name="key">要读取的 Redis 键。</param>
        /// <returns>键不存在时返回 <see cref="RedisValue.Null"/>，空字符串仍视为命中。</returns>
        Task<RedisValue> StringGetAsync(RedisKey key);

        /// <summary>
        /// 写入字符串值，覆盖已有值及其过期时间。
        /// </summary>
        /// <param name="key">要写入的 Redis 键。</param>
        /// <param name="value">待写入的原始值。</param>
        /// <param name="expiry">从写入时起计算的有效期，传入 <c>null</c> 表示不过期。</param>
        /// <returns>写入成功时返回 <c>true</c>。</returns>
        Task<bool> StringSetAsync(RedisKey key, RedisValue value, TimeSpan? expiry = null);

        /// <summary>
        /// 仅在键仍满足回源前的读取条件时写入缓存，避免覆盖并发写入的新值。
        /// </summary>
        /// <param name="key">要回填的 Redis 键。</param>
        /// <param name="expected">回源前读到的原始值。传入 <see cref="RedisValue.Null"/> 时要求键不存在，否则要求当前值与原值相同。</param>
        /// <param name="value">回源后待写入的新值。</param>
        /// <param name="expiry">回填成功后新值的有效期，传入 <c>null</c> 表示不过期。</param>
        /// <returns>回填成功时返回 <c>true</c>。条件不满足时返回 <c>false</c>，保留当前值及其过期时间。</returns>
        Task<bool> TryFillAsync(RedisKey key, RedisValue expected, RedisValue value, TimeSpan? expiry);

        /// <summary>
        /// 删除指定的键及其关联值。
        /// </summary>
        /// <param name="key">要删除的 Redis 键。</param>
        /// <returns>实际删除了该键时返回 <c>true</c>，键不存在时返回 <c>false</c>。</returns>
        Task<bool> KeyDeleteAsync(RedisKey key);

        /// <summary>
        /// 批量删除指定的键及其关联值。
        /// </summary>
        /// <param name="keys">要删除的 Redis 键数组。</param>
        /// <returns>实际删除的键数。忽略不存在的键，同一个键只计一次。</returns>
        Task<long> KeyDeleteAsync(RedisKey[] keys);

        /// <summary>
        /// 设置或移除已有键的过期时间。
        /// </summary>
        /// <param name="key">要调整有效期的 Redis 键。</param>
        /// <param name="expiry">从当前时刻起计算的有效期，传入 <c>null</c> 表示移除过期时间。</param>
        /// <returns>设置或移除成功时返回 <c>true</c>。键不存在或尝试移除不存在的过期时间时返回 <c>false</c>。</returns>
        Task<bool> KeyExpireAsync(RedisKey key, TimeSpan? expiry);

        /// <summary>
        /// 检查指定的键是否存在。
        /// </summary>
        /// <param name="key">要检查的 Redis 键。</param>
        /// <returns>键存在时返回 <c>true</c>，否则返回 <c>false</c>。</returns>
        Task<bool> KeyExistsAsync(RedisKey key);

        /// <summary>
        /// 原子累加整数，保留已有键的过期时间。键不存在时从零开始累加，新键不过期。
        /// </summary>
        /// <param name="key">计数器的 Redis 键。</param>
        /// <param name="value">增量，负数表示递减。</param>
        /// <returns>本次累加后的计数值。</returns>
        /// <exception cref="RedisServerException">已有值不是有效整数，或累加结果超出 64 位有符号整数范围。</exception>
        Task<long> StringIncrementAsync(RedisKey key, long value);

        /// <summary>
        /// 按通配符模式扫描一批键。即使本批未匹配到键，也应继续扫描直到返回的游标为零。
        /// </summary>
        /// <param name="cursor">首次扫描传入零，后续传入上一次返回的游标。</param>
        /// <param name="pattern">用于匹配完整键名的 Redis 通配符模式。</param>
        /// <param name="count">建议本次扫描的元素数量，不保证返回相同数量的键。</param>
        /// <returns>下一次扫描的游标和本批匹配的键。不同批次可能返回重复的键。</returns>
        Task<RedisScanResult> ScanAsync(ulong cursor, string pattern, int count);
    }
}
