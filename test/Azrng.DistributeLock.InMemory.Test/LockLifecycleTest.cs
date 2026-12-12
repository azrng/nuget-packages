using System.Runtime.CompilerServices;
using Azrng.DistributeLock.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Azrng.DistributeLock.InMemory.Test;

public class LockLifecycleTest
{
    private static readonly TimeSpan Lease = TimeSpan.FromMilliseconds(450);
    private readonly ILockProvider _provider;

    public LockLifecycleTest(ILockProvider provider) => _provider = provider;

    [Fact]
    public void RepeatedRegistrationResolvesOneProvider()
    {
        using var services = new ServiceCollection().AddLogging().AddInMemory().AddInMemory().BuildServiceProvider();
        Assert.Single(services.GetServices<ILockProvider>());
    }

    [Fact]
    public async Task TooShortLeaseRequiresExplicitlyDisablingRenewal()
    {
        var key = Guid.NewGuid().ToString();
        var shortLease = TimeSpan.FromMilliseconds(50);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _provider.LockAsync(key, shortLease));
        await using var owner = await _provider.LockAsync(key, shortLease, autoExtend: false);
        Assert.NotNull(owner);
    }

    [Fact]
    public async Task CannotAcquireAgainBeforeOrAfterDispose()
    {
        await using var owner = await _provider.LockAsync(Guid.NewGuid().ToString());
        Assert.NotNull(owner);
        await Assert.ThrowsAsync<InvalidOperationException>(() => owner.LockAsync(Lease, TimeSpan.Zero));
        await owner.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => owner.LockAsync(Lease, TimeSpan.Zero));
    }

    [Fact]
    public async Task AbandonedInstanceStopsRenewing()
    {
        var key = Guid.NewGuid().ToString();
        var weak = await AcquireWithoutKeepingHandle(key);
        for (var i = 0; i < 10 && weak.IsAlive; i++)
        {
            await Task.Delay(60);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.False(weak.IsAlive);
        await using var next = await _provider.LockAsync(key, getLockTimeOut: TimeSpan.FromSeconds(2));
        Assert.NotNull(next);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> AcquireWithoutKeepingHandle(string key)
    {
        var owner = await _provider.LockAsync(key, Lease);
        Assert.NotNull(owner);
        return new WeakReference(owner);
    }

    [Fact]
    public async Task UnusedExpiredKeyIsCollectedWithoutFurtherRequests()
    {
        var key = await AbandonUniqueKey();
        await AssertCollectedAsync(key);
        GC.KeepAlive(_provider);
    }

    [Fact]
    public async Task CleanupDoesNotKeepUnusedProviderAliveForLongLease()
    {
        var key = await AbandonProvider();
        await AssertCollectedAsync(key);
    }

    private static async Task AssertCollectedAsync(WeakReference reference)
    {
        for (var i = 0; i < 20 && reference.IsAlive; i++)
        {
            await Task.Delay(150);
            GC.Collect();
        }

        Assert.False(reference.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> AbandonProvider()
    {
        var provider = new InMemoryLockProvider(NullLogger<InMemoryLockProvider>.Instance);
        var key = Guid.NewGuid().ToString();
        var owner = await provider.LockAsync(key, TimeSpan.FromMinutes(10), autoExtend: false);
        Assert.NotNull(owner);
        return new WeakReference(key);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private async Task<WeakReference> AbandonUniqueKey()
    {
        var key = Guid.NewGuid().ToString();
        var owner = await _provider.LockAsync(key, TimeSpan.FromMilliseconds(150), autoExtend: false);
        Assert.NotNull(owner);
        return new WeakReference(key);
    }

    [Fact]
    public async Task UnexpectedCancellationIsRetriedAndNotifiesLoss()
    {
        var source = new TestSource { Renew = () => Task.FromCanceled<bool>(new CancellationToken(true)) };
        await using var owner = Create(source);
        Assert.True(await owner.LockAsync(Lease, TimeSpan.Zero));
        await WaitForLoss(owner);
        Assert.InRange(owner.ExtendFailureCount, 2, 3);
    }

    [Fact]
    public async Task HungRenewalCannotOutliveLeaseSilently()
    {
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var owner = Create(new TestSource { Renew = () => pending.Task });
        Assert.True(await owner.LockAsync(Lease, TimeSpan.Zero));
        try
        {
            await WaitForLoss(owner);
        }
        finally
        {
            pending.TrySetResult(true);
        }
    }

    [Fact]
    public async Task ReleaseErrorIsObservableAndDisposeRemainsIdempotent()
    {
        var source = new TestSource { ReleaseError = new InvalidOperationException() };
        var owner = Create(source);
        Assert.True(await owner.LockAsync(Lease, TimeSpan.Zero));
        await Assert.ThrowsAsync<InvalidOperationException>(() => owner.DisposeAsync().AsTask());
        await owner.DisposeAsync();
        Assert.Equal(1, source.ReleaseCount);
    }

    private static LockInstance Create(TestSource source) =>
        new(source, "key", "value", NullLogger.Instance, true, Lease);

    private static async Task WaitForLoss(LockInstance owner)
    {
        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = owner.LockLostToken.Register(() => lost.TrySetResult());
        await lost.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    private sealed class TestSource : ILockDataSourceProvider
    {
        public Func<Task<bool>> Renew { get; init; } = () => Task.FromResult(true);
        public Exception? ReleaseError { get; init; }
        public int ReleaseCount { get; private set; }
        public Task<bool> TakeLockAsync(string key, string value, TimeSpan expire, TimeSpan timeout) => Task.FromResult(true);
        public Task<bool> ExtendLockAsync(string key, string value, TimeSpan expire) => Renew();

        public Task ReleaseLockAsync(string key, string value)
        {
            ReleaseCount++;
            return ReleaseError == null ? Task.CompletedTask : Task.FromException(ReleaseError);
        }
    }
}
