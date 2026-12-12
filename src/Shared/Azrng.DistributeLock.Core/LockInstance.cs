using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Azrng.DistributeLock.Core;

/// <summary>
/// 单次持有的分布式锁，使用 await using 释放。
/// </summary>
public sealed class LockInstance : IAsyncDisposable
{
    private static readonly TimeSpan MinimumAutoExtendLease = TimeSpan.FromMilliseconds(100);
    private const int MaxExtendFailureCount = 3;
    private readonly ILockDataSourceProvider _lockDataSourceProvider;
    private readonly string _lockValue;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _lifecycle = new(1, 1);
    private readonly CancellationTokenSource _lockLostCts = new();
    private CancellationTokenSource? _stop;
    private Task? _renewal;
    private bool _lockTook;
    private int _disposedFlag;
    private int _extendFailureCount;

    /// <summary>
    /// 初始化分布式锁实例。锁值应唯一标识本次持有者。
    /// </summary>
    public LockInstance(ILockDataSourceProvider lockDataSourceProvider,
                        string lockKey,
                        string lockValue,
                        ILogger logger,
                        bool autoExtend,
                        TimeSpan expireTime)
    {
        _lockDataSourceProvider = lockDataSourceProvider;
        LockKey = lockKey;
        _lockValue = lockValue;
        _logger = logger;
        IsAutoExtendEnabled = autoExtend;
        ExpireTime = expireTime;
        LockLostToken = _lockLostCts.Token;
    }

    /// <summary>
    /// 获取锁的键
    /// </summary>
    public string LockKey { get; }

    /// <summary>
    /// 获取锁是否已释放
    /// </summary>
    public bool IsDisposed => Volatile.Read(ref _disposedFlag) == 1;

    /// <summary>
    /// 获取是否启用自动续期
    /// </summary>
    public bool IsAutoExtendEnabled { get; }

    /// <summary>
    /// 获取锁的租期
    /// </summary>
    public TimeSpan ExpireTime { get; private set; }

    /// <summary>
    /// 获取连续续期失败次数
    /// </summary>
    public int ExtendFailureCount => Volatile.Read(ref _extendFailureCount);

    /// <summary>
    /// 自动续期明确失败或无法及时确认所有权时取消，长耗时业务应监听此令牌。
    /// </summary>
    public CancellationToken LockLostToken { get; }

    /// <summary>
    /// 获取锁。已持有或已释放的实例不能再次获取。
    /// </summary>
    /// <param name="expire">锁的租期，开启自动续期时至少 100 毫秒</param>
    /// <param name="getLockTimeOut">获取锁的超时时间，零表示只尝试一次</param>
    /// <returns>获取成功返回 true，竞争超时返回 false</returns>
    public async Task<bool> LockAsync(TimeSpan expire, TimeSpan getLockTimeOut)
    {
        if (expire <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(expire), "锁的过期时间必须大于0");
        if (IsAutoExtendEnabled && expire < MinimumAutoExtendLease)
            throw new ArgumentOutOfRangeException(nameof(expire), "自动续期的租期至少为 100 毫秒");
        if (getLockTimeOut < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(getLockTimeOut), "获取锁的超时时间不能小于0");

        // 获取和释放串行化，防止释放先完成、随后获取成功却无人解锁。
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsDisposed)
                throw new ObjectDisposedException(nameof(LockInstance));
            if (_lockTook)
                throw new InvalidOperationException("锁实例不能重复获取");

            Stopwatch? lease;
            if (_lockDataSourceProvider is PollingLockDataSource source)
            {
                lease = await source.AcquireAsync(LockKey, _lockValue, expire, getLockTimeOut).ConfigureAwait(false);
            }
            else
            {
                var acquired = await _lockDataSourceProvider.TakeLockAsync(LockKey, _lockValue, expire, getLockTimeOut)
                    .ConfigureAwait(false);
                lease = acquired ? Stopwatch.StartNew() : null;
            }

            if (lease == null)
                return false;

            _lockTook = true;
            ExpireTime = expire;
            if (IsAutoExtendEnabled)
            {
                _stop = new CancellationTokenSource();
                _renewal = RenewAsync(new WeakReference<LockInstance>(this), lease, expire, _stop.Token);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    // 定时等待期间只保留弱引用，调用方遗忘释放且实例被回收后停止续期。
    private static async Task RenewAsync(WeakReference<LockInstance> owner, Stopwatch lease, TimeSpan expire,
        CancellationToken stop)
    {
        var interval = TimeSpan.FromMilliseconds(Math.Min(10_000, expire.TotalMilliseconds / 3));
        var delay = interval - lease.Elapsed;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, stop).ConfigureAwait(false);
                if (!owner.TryGetTarget(out var instance) || instance.IsDisposed)
                    return;

                var renewed = await instance.RenewOnceAsync(lease, stop).ConfigureAwait(false);
                if (renewed == null)
                    return;

                // 异常重试也受上一次已确认租期约束，不能从失败时重新计算租期。
                delay = instance.ExtendFailureCount > 0
                    ? TimeSpan.FromMilliseconds(Math.Min(500, (expire - lease.Elapsed).TotalMilliseconds / 3))
                    : interval - renewed.Elapsed;
                lease = renewed;
                instance = null;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // 正常释放。
        }
    }

    private async Task<Stopwatch?> RenewOnceAsync(Stopwatch lease, CancellationToken stop)
    {
        var remaining = ExpireTime - lease.Elapsed;
        if (remaining > TimeSpan.Zero)
        {
            try
            {
                var next = Stopwatch.StartNew();
                var pending = _lockDataSourceProvider.ExtendLockAsync(LockKey, _lockValue, ExpireTime);
                var success = await pending.WaitAsync(remaining, stop).ConfigureAwait(false);
                if (success && lease.Elapsed < ExpireTime)
                {
                    Volatile.Write(ref _extendFailureCount, 0);
                    return next;
                }

                // 返回 false 表示持有者已改变或租期已过，重试不能恢复互斥性。
                Interlocked.Increment(ref _extendFailureCount);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex)
            {
                var failures = Interlocked.Increment(ref _extendFailureCount);
                _logger.LogWarning(ex, "锁 {LockKey} 续期异常，连续失败 {FailureCount} 次", LockKey, failures);
                if (failures < MaxExtendFailureCount && lease.Elapsed < ExpireTime)
                    return lease;
            }
        }

        if (!stop.IsCancellationRequested)
        {
            _logger.LogError("锁 {LockKey} 已丢失或租期内未确认续期，停止续期", LockKey);
            try
            {
                _lockLostCts.Cancel();
            }
            catch (AggregateException ex)
            {
                _logger.LogError(ex, "锁 {LockKey} 的丢失通知回调异常", LockKey);
            }
        }

        return null;
    }

    /// <summary>
    /// 停止续期并按持有者身份释放，底层释放异常会传递给调用方。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsDisposed)
                return;
            Volatile.Write(ref _disposedFlag, 1);

            try
            {
                _stop?.Cancel();
                // 丢锁回调可能主动释放实例，此时不能等待正在执行回调的任务本身。
                if (_renewal != null && !LockLostToken.IsCancellationRequested)
                    await _renewal.ConfigureAwait(false);
            }
            finally
            {
                _stop?.Dispose();
                _lockLostCts.Dispose();
                if (_lockTook)
                    await _lockDataSourceProvider.ReleaseLockAsync(LockKey, _lockValue).ConfigureAwait(false);
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }
}
