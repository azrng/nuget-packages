using Azrng.DataAccess.Helper;
using Npgsql;
using Azrng.Core.Model;
using Dapper;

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
    public async Task ConnectionTestDistinguishesFailureFromCancellation()
    {
        IDbHelper db = new PostgresSqlDbHelper("invalid");
        Assert.False(await db.ConnectionTestAsync());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => db.ConnectionTestAsync(new CancellationToken(true)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => db.QueryArrayLimitedAsync("select 1", 0));
    }

    [Fact]
    public async Task CancelAndTimeoutDuringHandshake()
    {
        // 只接受本地连接，不响应握手，避免依赖外部不可达地址。
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var config = new DataSourceConfig
        {
            Host = "127.0.0.1",
            Port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port,
            User = "test",
            DbName = "test",
            ConnectTimeout = 10
        };
        var deadline = TimeSpan.FromSeconds(5);
        using var source = new CancellationTokenSource();
        var pending = new PostgresSqlDbHelper(config).ConnectionTestAsync(source.Token);
        using var peer = await listener.AcceptTcpClientAsync().WaitAsync(deadline);
        Assert.False(pending.IsCompleted);
        source.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(deadline));

        config.ConnectTimeout = 1;
        var timeout = new PostgresSqlDbHelper(config).ConnectionTestAsync();
        using var secondPeer = await listener.AcceptTcpClientAsync().WaitAsync(deadline);
        Assert.False(await timeout.WaitAsync(deadline));
    }

    [Fact]
    public void ConnectionTimeoutUsesDriverSettings()
    {
        var config = new DataSourceConfig { Host = "localhost", Port = 5432, ConnectTimeout = 7 };
        string Build(DatabaseType type) => DataSourceConnectionStringBuilder.Build(type, config);
        Assert.Equal(7, new NpgsqlConnectionStringBuilder(Build(DatabaseType.PostgresSql)).Timeout);
        Assert.Equal(7u, new MySqlConnector.MySqlConnectionStringBuilder(Build(DatabaseType.MySql)).ConnectionTimeout);
        Assert.Equal(7, new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(Build(DatabaseType.SqlServer)).ConnectTimeout);
        Assert.Contains("(CONNECT_TIMEOUT=7)", Build(DatabaseType.Oracle));
        Assert.Throws<NotSupportedException>(() => Build(DatabaseType.Sqlite));
        Assert.Throws<NotSupportedException>(() => Build(DatabaseType.ClickHouse));
        config.ConnectTimeout = 0;
        Assert.Throws<ArgumentOutOfRangeException>(() => Build(DatabaseType.PostgresSql));
    }

    [PostgresFact]
    public async Task SessionPreservesTransactionAcrossCommands()
    {
        IDbHelper db = new PostgresSqlDbHelper(Connection);
        Assert.True(await db.ConnectionTestAsync(default));
        await using var session = await db.OpenSessionAsync();
        await session.ExecuteAsync("create temporary table session_values (n int)");
        await using (var transaction = await session.BeginTransactionAsync())
        {
            await session.ExecuteAsync("insert into session_values values (42)", transaction: transaction);
            Assert.Equal(42, await session.ExecuteScalarAsync<int>("select n from session_values", transaction: transaction));
            await transaction.RollbackAsync();
        }
        Assert.Equal(0, await session.ExecuteScalarAsync<int>("select count(*) from session_values"));
        await using var committed = await session.BeginTransactionAsync();
        await session.ExecuteAsync("insert into session_values values (7)", transaction: committed);
        await committed.CommitAsync();
        Assert.Equal(7, await session.ExecuteScalarAsync<int>("select n from session_values"));
    }

    [PostgresFact]
    public async Task LimitExcludesHeaderAndDetectsExtraRow()
    {
        IDbHelper db = new PostgresSqlDbHelper(Connection);
        const string sql = "select generate_series(1, @n) as value";
        var limited = await db.QueryArrayLimitedAsync(sql, 2, new { n = 10000 });
        Assert.True(limited.WasTruncated);
        Assert.Equal(3, limited.Rows.Length);
        Assert.Equal("value", limited.Rows[0][0]);
        Assert.Equal(2, limited.Rows[2][0]);
        var exact = await db.QueryArrayLimitedAsync(sql, 2, new { n = 2 }, header: false);
        Assert.False(exact.WasTruncated);
        Assert.Equal(2, exact.Rows.Length);
        var empty = await db.QueryArrayLimitedAsync(sql, 1, new { n = 0 }, header: false);
        Assert.False(empty.WasTruncated);
        Assert.Empty(empty.Rows);
    }

    [PostgresFact]
    public async Task SingleResultAndCountTimeout()
    {
        IDbHelper db = new PostgresSqlDbHelper(Connection);
        await AssertTimeout(db.QueryScalarAsync<int>(SlowSql, null, 1));
        await AssertTimeout(db.QueryFirstAsync<int>(SlowSql, null, 1));
        await AssertTimeout(db.QueryFirstOrDefaultAsync<int>(SlowSql, null, 1));
        await AssertTimeout(db.GetDataCountAsync(SlowSql, null, 1));
        Assert.Null(await db.QueryFirstOrDefaultAsync<string>("select 'x' where false", null, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.QueryFirstAsync<int>("select 1 where false", null, 1));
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
            token => db.QueryFirstAsync<int>(SlowSql, null, 15, token),
            token => db.QueryFirstOrDefaultAsync<int>(SlowSql, null, 15, token),
            token => db.QueryScalarAsync<int>(SlowSql, null, 15, token),
            token => db.GetDataCountAsync(SlowSql, null, 15, token),
            token => db.QueryArrayLimitedAsync(SlowSql, 1, cancellationToken: token),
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
