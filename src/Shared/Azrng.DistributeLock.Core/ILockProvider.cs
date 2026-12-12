namespace Azrng.DistributeLock.Core
{
    /// <summary>
    /// 锁提供程序
    /// </summary>
    public interface ILockProvider
    {
        /// <summary>
        /// 开启分布式锁
        /// </summary>
        /// <param name="lockKey">分布式锁的key</param>
        /// <param name="expire">租期，默认 5 秒。开启自动续期时至少 100 毫秒</param>
        /// <param name="getLockTimeOut">取锁超时，默认 5 秒。零表示只尝试一次，不轮询</param>
        /// <param name="autoExtend">是否自动延期</param>
        /// <returns>如果获取不到锁返回null</returns>
        /// <remarks>
        /// 使用 await using 释放锁。长耗时任务应监听 <see cref="LockInstance.LockLostToken"/>，
        /// 在丢失所有权或无法及时确认续期时停止业务。
        /// </remarks>
        Task<LockInstance?> LockAsync(string lockKey, TimeSpan? expire = null, TimeSpan? getLockTimeOut = null,
            bool autoExtend = true);
    }
}
