using Azrng.DataAccess.Helper;
using Npgsql;

namespace Azrng.DataAccess.Test;

public class CommandControlTests
{
    private const string Variable = "AZRNG_DATAACCESS_PG_CONN";
    private const string SlowSql = "select 1 as value from pg_sleep(10)";
    private static string Connection => Environment.GetEnvironmentVariable(Variable)!;

    public sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Connection))
                Skip = $"未设置 PostgreSQL 测试连接变量 {Variable}";
        }
    }

    [Fact]
    public async Task AlreadyCancelled_DoesNotOpenConnection()
    {
        IDbHelper db = new PostgresSqlDbHelper("invalid");
        await AssertCancellation(db, new CancellationToken(true));
    }

    [PostgresFact]
    public async Task CancelRunningCommands()
    {
        await AssertCancellation(new PostgresSqlDbHelper(Connection), default);
    }

    private static async Task AssertCancellation(IDbHelper db, CancellationToken initial)
    {
        Func<CancellationToken, Task>[] calls =
        [
            token => db.ExecuteAsync(SlowSql, null, 15, token),
            token => db.QueryArrayAsync(SlowSql, null, true, 15, token),
            token => db.QueryAsync<int>(SlowSql, null, 15, token),
            token => db.GetSplitPageDataAsync<int>(SlowSql, 1, 1, null, "value", "asc", 15, token)
        ];

        foreach (var call in calls)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(initial);
            source.CancelAfter(500);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                call(source.Token).WaitAsync(TimeSpan.FromSeconds(5)));
        }
    }

    [PostgresFact]
    public async Task CancelWhileReadingRows()
    {
        IDbHelper db = new PostgresSqlDbHelper(Connection);
        // 首行超过发送缓冲区，第二行延迟返回，让取消发生在读取阶段。
        const string sql = "select repeat('x', 65536) union all select 'y' from pg_sleep(10)";
        using var source = new CancellationTokenSource(500);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            db.QueryArrayAsync(sql, null, false, 15, source.Token).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [PostgresFact]
    public async Task TimeoutDuringQueryAndLockWait()
    {
        IDbHelper db = new PostgresSqlDbHelper(Connection);
        await using var owner = new NpgsqlConnection(Connection);
        await owner.OpenAsync();
        await using var transaction = await owner.BeginTransactionAsync();
        // 随机事务锁随事务结束释放，不依赖业务表。
        var key = Random.Shared.NextInt64();
        const string sql = "select pg_advisory_xact_lock(@key)";
        await using var command = new NpgsqlCommand(sql, owner, transaction);
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteNonQueryAsync();

        foreach (var query in new[] { SlowSql, sql })
        {
            var args = query == sql ? new { key } : null;
            await AssertTimeout(db.ExecuteAsync(query, args, commandTimeout: 1));
            await AssertTimeout(db.QueryArrayAsync(query, args, true, commandTimeout: 1));
        }
    }

    private static async Task AssertTimeout(Task task)
    {
        var error = await Assert.ThrowsAsync<NpgsqlException>(() => task.WaitAsync(TimeSpan.FromSeconds(6)));
        Assert.IsType<TimeoutException>(error.InnerException);
    }

    [PostgresFact]
    public async Task PreserveParametersAndHeaders()
    {
        IDbHelper db = new PostgresSqlDbHelper(Connection);
        const string sql = "select @n as value";
        var args = new { n = 42 };
        var rows = await db.QueryArrayAsync(sql, args);
        Assert.Equal("value", rows[0][0]);
        Assert.Equal(42, rows[1][0]);
        Assert.Equal(42, Assert.Single(await db.QueryArrayAsync(sql, args, false, 5))[0]);
        Assert.Equal(await db.ExecuteAsync(sql, args), await db.ExecuteAsync(sql, args, 5));
    }
}
