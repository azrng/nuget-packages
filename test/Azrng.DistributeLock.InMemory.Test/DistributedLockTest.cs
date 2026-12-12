using Azrng.DistributeLock.Core;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Azrng.DistributeLock.InMemory.Test;

public class DistributedLockTest
{
    private readonly ILockProvider _lockProvider;
    private readonly ITestOutputHelper _testOutputHelper;
    private readonly ILogger<DistributedLockTest> _logger;

    public DistributedLockTest(ILockProvider lockProvider, ITestOutputHelper testOutputHelper, ILogger<DistributedLockTest> logger)
    {
        _lockProvider = lockProvider;
        _testOutputHelper = testOutputHelper;
        _logger = logger;
    }

    /// <summary>
    /// 正常可以获取到锁的 示例
    /// </summary>
    [Fact]
    public async Task GetLock_ReturnOk()
    {
        _logger.LogInformation("开始获取锁");
        await using var lockObject = await _lockProvider.LockAsync(Guid.NewGuid().ToString(), TimeSpan.FromSeconds(5));
        Assert.NotNull(lockObject);
        Assert.Equal(1, await SumAsync());
    }

    [Fact]
    public async Task MulitCase_GetLockFail_ReturnOk()
    {
        var key = Guid.NewGuid().ToString();
        await using var owner = await _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.NotNull(owner);
        await using var immediate = await _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.Null(immediate);
        await using var waiter = await _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.FromMilliseconds(150));
        Assert.Null(waiter);
    }

    [Fact]
    public async Task MulitCase_GetLock_DelaySuccess_ReturnOk()
    {
        var key = Guid.NewGuid().ToString();
        await using var owner = await _lockProvider.LockAsync(key);
        Assert.NotNull(owner);
        var pending = _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.FromSeconds(2));
        await Task.Delay(100);
        Assert.False(pending.IsCompleted);
        await owner.DisposeAsync();
        await using var next = await pending;
        Assert.NotNull(next);
    }

    [Fact]
    public async Task MulitCase_Lock_AutoExtend_ReturnOk()
    {
        var key = Guid.NewGuid().ToString();
        await using var owner = await _lockProvider.LockAsync(key, TimeSpan.FromMilliseconds(600));
        Assert.NotNull(owner);
        await Task.Delay(1200);
        await using var waiter = await _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.FromMilliseconds(150));
        Assert.Null(waiter);
        Assert.False(owner.LockLostToken.IsCancellationRequested);
    }

    /// <summary>
    /// 同一时刻只有一个调用方能进入临界区
    /// </summary>
    [Fact]
    public async Task OrderOutput_ReturnOk()
    {
        var key = Guid.NewGuid().ToString();
        var active = 0;
        var completed = 0;
        var tasks = Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var owner = await _lockProvider.LockAsync(key);
            Assert.NotNull(owner);
            Assert.Equal(1, Interlocked.Increment(ref active));
            await Task.Delay(20);
            Interlocked.Increment(ref completed);
            Interlocked.Decrement(ref active);
        });
        await Task.WhenAll(tasks);
        Assert.Equal(8, completed);
    }

    /// <summary>
    /// 购买商品 测试是否会超卖
    /// </summary>
    [Fact]
    public async Task BuyShop_ReturnOk()
    {
        var key = Guid.NewGuid().ToString();
        var stock = 2; //商品库存
        var taskCount = 5; //线程数量

        var taskList = new List<Task>();
        for (var i = 0; i < taskCount; i++)
        {
            var curr = Task.Run(async () =>
            {
                await using var lockObject = await _lockProvider.LockAsync(key);
                if (lockObject is null)
                {
                    _testOutputHelper.WriteLine($"线程:{Task.CurrentId} 拿不到锁,暂停消费");
                    return;
                }

                _testOutputHelper.WriteLine($"线程:{Task.CurrentId} 拿到了锁,开始消费了");
                if (stock <= 0)
                {
                    _testOutputHelper.WriteLine($"库存不足,线程:{Task.CurrentId} 抢购失败!");
                    return;
                }

                stock--;

                //模拟处理业务
                await Task.Delay(50);

                _testOutputHelper.WriteLine($"线程:{Task.CurrentId} 消费完毕!剩余 {stock} 个");
            });
            taskList.Add(curr);
        }

        await Task.WhenAll(taskList);

        _testOutputHelper.WriteLine($"库存数量：{stock.ToString()}");
        Assert.Equal(0, stock);
    }

    /// <summary>
    /// 异步私有方法
    /// </summary>
    /// <returns></returns>
    private async Task<int> SumAsync()
    {
        _testOutputHelper.WriteLine("拿到锁开始执行");
        await Task.Delay(50);
        _testOutputHelper.WriteLine("我是异步方法");

        return 1;
    }
}