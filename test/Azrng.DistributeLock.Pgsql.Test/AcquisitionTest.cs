using Azrng.DistributeLock.Core;
using Azrng.DistributeLock.PostgreSql;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Azrng.DistributeLock.Pgsql.Test;

public class AcquisitionTest
{
    private readonly ILockProvider _provider;
    private readonly DbLockOptions _options;

    public AcquisitionTest(ILockProvider provider, IOptions<DbLockOptions> options)
    {
        _provider = provider;
        _options = options.Value;
    }

    [PostgresFact]
    public async Task WaiterDoesNotStarveRenewalOrRelease()
    {
        var cs = new NpgsqlConnectionStringBuilder(_options.ConnectionString)
        {
            MaxPoolSize = 1, MinPoolSize = 0, ApplicationName = Guid.NewGuid().ToString()
        };
        using var services = new ServiceCollection().AddLogging().AddDbLockProvider(cs.ConnectionString).BuildServiceProvider();
        var provider = services.GetRequiredService<ILockProvider>();
        var key = Guid.NewGuid().ToString();
        await using var owner = await provider.LockAsync(key, TimeSpan.FromMilliseconds(600));
        Assert.NotNull(owner);
        await using var waiter = await provider.LockAsync(key, getLockTimeOut: TimeSpan.FromMilliseconds(1400));
        Assert.Null(waiter);
        Assert.False(owner.LockLostToken.IsCancellationRequested);

        var pending = provider.LockAsync(key, getLockTimeOut: TimeSpan.FromSeconds(2));
        await Task.Delay(100);
        await owner.DisposeAsync();
        await using var next = await pending;
        Assert.NotNull(next);
    }

    [PostgresFact]
    public async Task BlockedInsertCannotReturnExpiredLease()
    {
        var key = Guid.NewGuid().ToString();
        await using var db = new NpgsqlConnection(_options.ConnectionString);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync(
            $"INSERT INTO {_options.Schema}.{_options.Table} (key, value, expire_time) VALUES (@key, 'test', clock_timestamp() AT TIME ZONE 'utc')",
            new { key }, tx);

        var pending = _provider.LockAsync(key, TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(120));
        var completed = await Task.WhenAny(pending, Task.Delay(900));
        await tx.RollbackAsync();
        await using var result = await pending;
        Assert.Same(pending, completed);
        Assert.Null(result);
        await using var next = await _provider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.NotNull(next);
    }

    [PostgresFact]
    public async Task RenewalWaitingForRowLockDoesNotReviveExpiredLease()
    {
        var key = Guid.NewGuid().ToString();
        await using var db = new NpgsqlConnection(_options.ConnectionString);
        await db.OpenAsync();
        var lease = TimeSpan.FromMilliseconds(1500);
        await using var owner = await _provider.LockAsync(key, lease);
        Assert.NotNull(owner);

        // 只锁住行而不更新它，迫使后台续期在判断所有权和落库之间等待。
        var read = $"SELECT expire_time FROM {_options.Schema}.{_options.Table} WHERE key = @key FOR UPDATE";
        await using var tx = await db.BeginTransactionAsync();
        var initial = await db.QuerySingleAsync<DateTime>(read, new { key }, tx);
        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = owner.LockLostToken.Register(() => lost.TrySetResult());

        // 客户端从发出命令开始计时，可能比数据库提前通知丢锁。持有行锁满一个租期再解除阻塞。
        await Task.Delay(lease);
        await lost.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var waiting = await db.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM pg_locks WHERE NOT granted AND pg_backend_pid() = ANY(pg_blocking_pids(pid)))",
            transaction: tx);
        Assert.True(waiting, "续期未在目标行锁上等待");
        await tx.RollbackAsync();

        // 重新取得行锁，等待在前面排队的续期执行完毕。
        var after = await db.QuerySingleOrDefaultAsync<DateTime?>(read, new { key });
        Assert.True(after == null || after == initial, "过期锁被迟到的续期重新延长");
        await using var next = await _provider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.NotNull(next);
    }

    [PostgresFact]
    public async Task ZeroWaitDoesNotWaitForUncommittedInsert()
    {
        var key = Guid.NewGuid().ToString();
        await using var db = new NpgsqlConnection(_options.ConnectionString);
        await db.OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        await db.ExecuteAsync(
            $"INSERT INTO {_options.Schema}.{_options.Table} (key, value, expire_time) VALUES (@key, 'test', clock_timestamp() AT TIME ZONE 'utc')",
            new { key }, tx);
        var pending = _provider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        var completed = await Task.WhenAny(pending, Task.Delay(1000));
        await tx.RollbackAsync();
        await using var result = await pending;
        Assert.Same(pending, completed);
        Assert.Null(result);
    }

    [PostgresFact]
    public async Task CleanupRemovesExpiredRowsAndKeepsActiveOwners()
    {
        using var services = new ServiceCollection().AddLogging()
            .AddDbLockProvider(_options.ConnectionString, _options.Schema, _options.Table).BuildServiceProvider();
        var provider = services.GetRequiredService<ILockProvider>();
        var key = Guid.NewGuid().ToString();
        await using var stale = await provider.LockAsync(key, TimeSpan.FromMilliseconds(150), autoExtend: false);
        Assert.NotNull(stale);
        await using var active = await provider.LockAsync(Guid.NewGuid().ToString());
        Assert.NotNull(active);
        await Task.Delay(300);

        // 新提供者首次释放时触发一次有限清理。
        var trigger = await provider.LockAsync(Guid.NewGuid().ToString());
        Assert.NotNull(trigger);
        await trigger.DisposeAsync();
        await using var db = new NpgsqlConnection(_options.ConnectionString);
        var rows = await db.QueryAsync<string>(
            $"SELECT key FROM {_options.Schema}.{_options.Table} WHERE key = @key OR key = @activeKey",
            new { key, activeKey = active.LockKey });
        Assert.Equal(active.LockKey, Assert.Single(rows));
    }

    [PostgresFact]
    public async Task ZeroWaitCanTakeExpiredRowInOneAttempt()
    {
        var key = Guid.NewGuid().ToString();
        await using var owner = await _provider.LockAsync(key, TimeSpan.FromMilliseconds(100), autoExtend: false);
        Assert.NotNull(owner);
        await Task.Delay(250);
        await using var next = await _provider.LockAsync(key, getLockTimeOut: TimeSpan.Zero);
        Assert.NotNull(next);
    }
}
