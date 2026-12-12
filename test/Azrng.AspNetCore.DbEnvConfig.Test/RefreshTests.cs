using Xunit;

namespace Azrng.AspNetCore.DbEnvConfig.Test;

public class RefreshTests
{
    [Fact]
    public void Normalize_RetainsSchema_AndValidatesTableAndTimer()
    {
        var options = new DbConfigOptions { CreateDbConnection = () => new FakeDbConnection(new FakeDatabaseState()) };
        options.Normalize();
        options.Normalize();
        Assert.Equal("config.system_config", options.FullTableName);
        options.TableName = "settings";
        options.Normalize();
        Assert.Null(options.Schema);
        foreach (var name in new[] { "cfg.", ".table", "cfg. " })
        {
            options.TableName = name;
            Assert.Throws<ArgumentException>(options.Normalize);
        }

        options.TableName = "settings";
        foreach (var interval in new[] { TimeSpan.Zero, TimeSpan.FromTicks(1), TimeSpan.FromDays(60) })
        {
            options.ReloadInterval = interval;
            Assert.Throws<ArgumentOutOfRangeException>(options.Normalize);
        }
    }

    [Fact]
    public async Task WhileReloadIsBlocked_PriorSnapshotIsAvailable()
    {
        var state = new FakeDatabaseState { Rows = { ("name", "old") } };
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var options = new DbConfigOptions { ReloadOnChange = false, CreateDbConnection = () => new FakeDbConnection(state) };
        options.Normalize();
        using var provider = new DbConfigurationProvider(options, new TrackingScriptService());
        provider.Load();
        options.CreateDbConnection = () =>
        {
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(5));
            return new FakeDbConnection(state);
        };
        state.Rows[0] = ("name", "new");
        var updating = Task.Run(provider.Load);
        try
        {
            Assert.True(entered.Wait(TimeSpan.FromSeconds(3)));
            var read = Task.Run(() => provider.TryGet("name", out var value) ? value : null);
            Assert.Equal("old", await read.WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally
        {
            release.Set();
            await updating;
        }
        Assert.True(provider.TryGet("name", out var current));
        Assert.Equal("new", current);
    }

    [Fact]
    public async Task TimeoutAndFailingSubscriber_DoNotLoseSnapshotOrStopPolling()
    {
        var calls = 0;
        var state = new FakeDatabaseState { Rows = { ("flag", "initial") } };
        var timeout = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var options = new DbConfigOptions
        {
            ReloadInterval = TimeSpan.FromMilliseconds(80),
            CreateDbConnection = () =>
            {
                var call = Interlocked.Increment(ref calls);
                if (call == 3) throw new TimeoutException();
                if (call == 4)
                {
                    timeout.SetResult();
                    release.Wait(TimeSpan.FromSeconds(4));
                    state.Rows[0] = ("flag", "intermediate");
                }
                if (call == 5) state.Rows[0] = ("flag", "recovered");
                return new FakeDbConnection(state);
            }
        };
        options.Normalize();
        using var provider = new DbConfigurationProvider(options, new TrackingScriptService());
        provider.Load();
        using var subscription = provider.GetReloadToken().RegisterChangeCallback(_ => throw new InvalidOperationException(), null);
        try
        {
            await timeout.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(provider.TryGet("FLAG", out var old));
            Assert.Equal("initial", old);
        }
        finally
        {
            release.Set();
        }
        Assert.True(SpinWait.SpinUntil(() => provider.TryGet("flag", out var s) && s == "recovered", 3000));
    }
}
