using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Azrng.DistributeLock.Core;

/// <summary>
/// 内置实现共享取锁的等待预算。每次尝试结束后再等待，避免持有连接休眠。
/// </summary>
internal abstract class PollingLockDataSource(ILogger logger) : ILockDataSourceProvider
{
    protected abstract Task<bool> TryTakeAsync(string key, string value, TimeSpan expire, Stopwatch lease, CancellationToken token);
    public abstract Task<bool> ExtendLockAsync(string lockKey, string lockValue, TimeSpan extendTime);
    public abstract Task ReleaseLockAsync(string lockKey, string lockValue);

    public async Task<bool> TakeLockAsync(string lockKey, string lockValue, TimeSpan expireTime, TimeSpan getLockTimeOut)
        => await AcquireAsync(lockKey, lockValue, expireTime, getLockTimeOut).ConfigureAwait(false) != null;

    internal async Task<Stopwatch?> AcquireAsync(string key, string value, TimeSpan expire, TimeSpan timeout)
    {
        var total = Stopwatch.StartNew();
        var once = timeout == TimeSpan.Zero;
        using var deadline = once ? null : new CancellationTokenSource(timeout);
        var token = deadline?.Token ?? CancellationToken.None;

        while (once || total.Elapsed < timeout)
        {
            // 以最后一次尝试开始的时间保守计算租期，避免把之前的轮询时间算入租期。
            var lease = Stopwatch.StartNew();
            var acquired = await TryTakeAsync(key, value, expire, lease, token).ConfigureAwait(false);
            if (acquired)
            {
                if (lease.Elapsed < expire && (once || total.Elapsed < timeout))
                    return lease;

                _ = ReleaseLateResultAsync(Task.FromResult(true), key, value);
                return null;
            }

            if (once || token.IsCancellationRequested)
                return null;

            await Task.Delay(10, token).ConfigureAwait(false);
        }

        return null;
    }

    // 仅对无法在后端撤回的操作使用。可取消的数据库命令应等待取消确认。
    protected async Task<bool> WaitForResultAsync(Task<bool> pending, string key, string value, CancellationToken token)
    {
        try
        {
            return await pending.WaitAsync(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            _ = ReleaseLateResultAsync(pending, key, value);
            return false;
        }
    }

    private async Task ReleaseLateResultAsync(Task<bool> pending, string key, string value)
    {
        try
        {
            if (await pending.ConfigureAwait(false))
                await ReleaseLockAsync(key, value).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (pending.IsCanceled)
        {
            // 操作自身已取消，无需补偿。
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "处理超时取锁结果失败，等待租期自然到期，锁键 {LockKey}", key);
        }
    }
}
