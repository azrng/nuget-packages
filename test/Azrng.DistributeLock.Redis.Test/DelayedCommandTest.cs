using System.Diagnostics;
using Azrng.DistributeLock.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Azrng.DistributeLock.Redis.Test;

/// <summary>
/// 模拟已发出、不能撤回的命令，避免暂停共享 Redis 服务。
/// </summary>
public class DelayedCommandTest
{
    [Fact]
    public async Task LateSuccessfulCommandReleasesOnlyItsOwnValue()
    {
        var source = new DelayedSource();
        var pending = source.TakeLockAsync("order", "first", TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(100));
        try
        {
            Assert.False(await pending.WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.False(source.Released.Task.IsCompleted);
        }
        finally
        {
            source.Response.TrySetResult(true);
        }

        var released = await source.Released.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(("order", "first"), released);
    }

    private sealed class DelayedSource : PollingLockDataSource
    {
        public DelayedSource() : base(NullLogger.Instance) { }

        public TaskCompletionSource<bool> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<(string, string)> Released { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task<bool> TryTakeAsync(string key, string value, TimeSpan expire, Stopwatch lease, CancellationToken token)
            => WaitForResultAsync(Response.Task, key, value, token);

        public override Task ReleaseLockAsync(string lockKey, string lockValue)
        {
            Released.SetResult((lockKey, lockValue));
            return Task.CompletedTask;
        }

        public override Task<bool> ExtendLockAsync(string lockKey, string lockValue, TimeSpan extendTime)
            => throw new NotSupportedException();
    }
}
