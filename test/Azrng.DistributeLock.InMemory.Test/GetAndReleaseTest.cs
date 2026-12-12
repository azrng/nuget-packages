using Azrng.DistributeLock.Core;

namespace Azrng.DistributeLock.InMemory.Test;

public class GetAndReleaseTest
{
    private readonly ILockProvider _lockProvider;

    public GetAndReleaseTest(ILockProvider lockProvider) => _lockProvider = lockProvider;

    [Fact]
    public async Task TestLock()
    {
        var key = Guid.NewGuid().ToString();
        var owner = await _lockProvider.LockAsync(key);
        Assert.NotNull(owner);
        await owner.DisposeAsync();

        await using var next = await _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.NotNull(next);
    }

    [Theory]
    [InlineData(10)]
    public async Task TestConcurrentAccessAsync(int numberOfThreads)
    {
        var key = Guid.NewGuid().ToString();
        var owner = await _lockProvider.LockAsync(key);
        Assert.NotNull(owner);
        var releases = Enumerable.Range(0, numberOfThreads)
            .Select(_ => Task.Run(async () => await owner.DisposeAsync()));
        await Task.WhenAll(releases);

        Assert.True(owner.IsDisposed);
        await using var next = await _lockProvider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.NotNull(next);
    }
}
