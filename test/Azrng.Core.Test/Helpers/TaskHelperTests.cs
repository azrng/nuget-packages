using Azrng.Core.Helpers;
using Azrng.Core.Results;
using FluentAssertions;
using Xunit;

namespace Azrng.Core.Test.Helpers;

public class TaskHelperTests
{
    [Fact]
    public async Task RunTimeLimitAsync_ShouldReturnResult_WhenCompletedInTime()
    {
        var result = await TaskHelper.RunTimeLimitAsync(async () =>
        {
            await Task.Delay(10);
            return 42;
        }, TimeSpan.FromSeconds(1));

        result.Should().Be(42);
    }

    [Fact]
    public async Task RunTimeLimitAsync_ShouldThrowTimeoutException_WhenOperationExceedsLimit()
    {
        Func<Task<int>> action = () => TaskHelper.RunTimeLimitAsync(async () =>
        {
            await Task.Delay(200);
            return 42;
        }, TimeSpan.FromMilliseconds(20));

        await action.Should().ThrowAsync<TimeoutException>();
    }

    [Fact]
    public async Task RunTimeLimitAsync_ShouldThrowOriginalException_WhenFuncFails()
    {
        // 失败时应传播原始异常，而不是 Wait 包装出的 AggregateException
        Func<Task<int>> action = () => TaskHelper.RunTimeLimitAsync<int>(async () =>
        {
            await Task.Delay(10);
            throw new InvalidOperationException("原始异常");
        }, TimeSpan.FromSeconds(5));

        (await action.Should().ThrowAsync<InvalidOperationException>())
            .And.Message.Should().Be("原始异常");
    }

    [Fact]
    public async Task TryWaitAsync_ShouldReturnSuccessBeforeTimeout()
    {
        var count = 0;

        var result = await TaskHelper.TryWaitAsync(async () =>
        {
            await Task.Yield();
            count++;
            return count >= 2
                ? ResultModel<int>.Success(99)
                : ResultModel<int>.Error("pending");
        }, TimeSpan.FromSeconds(3));

        result.IsSuccess.Should().BeTrue();
        result.Data.Should().Be(99);
    }

    [Fact]
    public async Task TryWaitAsync_WithShortTimeout_ShouldExecuteAtLeastOnce()
    {
        //超时窗口小于一个周期(1s)时，原实现一次都不执行 func 直接返回超时
        var count = 0;

        var result = await TaskHelper.TryWaitAsync(() =>
        {
            count++;
            return Task.FromResult(ResultModel<int>.Success(42));
        }, TimeSpan.FromMilliseconds(200));

        result.IsSuccess.Should().BeTrue();
        result.Data.Should().Be(42);
        count.Should().Be(1);
    }

    [Fact]
    public async Task TryWaitAsync_ShouldNotPollAgainAfterDeadline()
    {
        var calls = 0;
        var result = await TaskHelper.TryWaitAsync(() => Task.FromResult(++calls == 1
            ? ResultModel<int>.Error("等待中")
            : ResultModel<int>.Success(1)), TimeSpan.FromMilliseconds(50));

        Assert.False(result.IsSuccess);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task TryWaitAsync_ShouldStopWaitingForPendingOperation()
    {
        var pending = new TaskCompletionSource<IResultModel<int>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = await TaskHelper.TryWaitAsync(() => pending.Task, TimeSpan.FromMilliseconds(50))
            .WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task Retry_ShouldPropagateCancellationWithoutRetrying()
    {
        var calls = 0;
        int Cancel()
        {
            calls++;
            throw new OperationCanceledException();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TaskHelper.ExecuteFuncWithRetryAsync<int>(() =>
            {
                calls++;
                return Task.FromCanceled<int>(new CancellationToken(true));
            }, 3, 0));
        Assert.Equal(1, calls);
        Assert.Throws<OperationCanceledException>(() => TaskHelper.ExecuteFuncWithRetry(Cancel, 3, 0));
        Assert.Equal(2, calls);
        Assert.Throws<OperationCanceledException>(() => TaskHelper.ExecuteActionWithRetry(() => Cancel(), 3, 0));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task ExecuteFuncWithRetryAsync_ShouldRetryUntilSuccess()
    {
        var count = 0;

        var result = await TaskHelper.ExecuteFuncWithRetryAsync(async () =>
        {
            await Task.Yield();
            count++;
            if (count < 3)
            {
                throw new InvalidOperationException("not yet");
            }

            return 7;
        }, maxAttempts: 3, delayInMilliseconds: 1);

        result.Should().Be(7);
        count.Should().Be(3);
    }

    [Fact]
    public void ExecuteFuncWithRetry_ShouldRetryUntilSuccess()
    {
        var count = 0;

        var result = TaskHelper.ExecuteFuncWithRetry(() =>
        {
            count++;
            if (count < 2)
            {
                throw new InvalidOperationException("not yet");
            }

            return 5;
        }, maxAttempts: 2, delayInMilliseconds: 1);

        result.Should().Be(5);
        count.Should().Be(2);
    }

    [Fact]
    public void ExecuteActionWithRetry_ShouldEventuallySucceed()
    {
        var count = 0;

        TaskHelper.ExecuteActionWithRetry(() =>
        {
            count++;
            if (count < 2)
            {
                throw new InvalidOperationException("not yet");
            }
        }, maxAttempts: 2, delayInMilliseconds: 1);

        count.Should().Be(2);
    }
}
