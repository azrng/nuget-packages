using System.Diagnostics;
using Azrng.DistributeLock.Core;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Azrng.DistributeLock.PostgreSql;

/// <summary>
/// 数据库锁数据源提供程序
/// </summary>
internal class DbLockDataSourceProvider : PollingLockDataSource
{
    private readonly string _connectionString;
    private readonly string _schema;
    private readonly string _table;
    private readonly ILogger _logger;
    private long _nextCleanup;

    public DbLockDataSourceProvider(string connectionString, string schema, string table, ILogger logger)
        : base(logger)
    {
        // 锁的获取、续期和释放独立提交，不应受业务事务回滚或提交时间影响。
        _connectionString = new NpgsqlConnectionStringBuilder(connectionString) { Enlist = false }.ConnectionString;
        _schema = schema;
        _table = table;
        _logger = logger;
    }

    protected override async Task<bool> TryTakeAsync(string key, string value, TimeSpan expire, Stopwatch lease, CancellationToken token)
    {
        // 冲突时只有已过期的记录可以被原子接管，等待期间不占用连接。
        var sql = $"""
            INSERT INTO {_schema}.{_table} AS held (key, value, expire_time)
            VALUES (@key, @value, (clock_timestamp() AT TIME ZONE 'utc') + make_interval(secs => @seconds))
            ON CONFLICT (key) DO UPDATE SET
                value = EXCLUDED.value,
                expire_time = (clock_timestamp() AT TIME ZONE 'utc') + make_interval(secs => @seconds)
            WHERE held.expire_time <= (clock_timestamp() AT TIME ZONE 'utc');
            """;
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(token).ConfigureAwait(false);
        // 零等待仍需执行一次 SQL，不能因未提交的冲突行而等待整个命令超时。
        sql = (token.CanBeCanceled ? "SET LOCAL lock_timeout = '10ms'; " : "SET LOCAL lock_timeout = '1ms'; ") + sql;

        try
        {
            var command = new CommandDefinition(sql, new { key, value, seconds = expire.TotalSeconds },
                cancellationToken: token);
            // 打开连接消耗等待预算，但此时锁尚未写入，不消耗租期。
            lease.Restart();
            return await connection.ExecuteAsync(command).ConfigureAwait(false) == 1;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            return false;
        }
    }

    public override async Task ReleaseLockAsync(string lockKey, string lockValue)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        var sql = $"DELETE FROM {_schema}.{_table} WHERE key = @lockKey AND value = @lockValue;";
        await connection.ExecuteAsync(sql, new { lockKey, lockValue }).ConfigureAwait(false);

        // 限频、分批回收不再使用的过期键，不阻塞正在续期或被接管的行。
        var now = Environment.TickCount64;
        var next = Volatile.Read(ref _nextCleanup);
        if (now < next || Interlocked.CompareExchange(ref _nextCleanup, now + 300_000, next) != next)
            return;

        var cleanup = $"""
            DELETE FROM {_schema}.{_table} WHERE ctid IN (
                SELECT ctid FROM {_schema}.{_table}
                WHERE expire_time <= (statement_timestamp() AT TIME ZONE 'utc')
                LIMIT 100 FOR UPDATE SKIP LOCKED
            );
            """;
        try
        {
            await connection.ExecuteAsync(cleanup, commandTimeout: 1).ConfigureAwait(false);
        }
        catch (NpgsqlException ex)
        {
            // 当前锁已经释放，维护操作失败不改变释放结果。
            _logger.LogWarning(ex, "清理过期锁记录失败，稍后再试");
        }
    }

    public override async Task<bool> ExtendLockAsync(string lockKey, string lockValue, TimeSpan extendTime)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        // 普通 UPDATE 可能在等待行锁前就判断了有效期。先锁定目标行，再按当时的数据库时间复查。
        var sql = $"""
            WITH held AS (
                SELECT key, value, expire_time FROM {_schema}.{_table}
                WHERE key = @lockKey AND value = @lockValue
                FOR UPDATE
            )
            UPDATE {_schema}.{_table} AS target
            SET expire_time = (clock_timestamp() AT TIME ZONE 'utc') + make_interval(secs => @seconds)
            FROM held
            WHERE target.key = held.key AND target.value = held.value
              AND held.expire_time > (clock_timestamp() AT TIME ZONE 'utc');
            """;
        return await connection.ExecuteAsync(sql, new { lockKey, lockValue, seconds = extendTime.TotalSeconds })
            .ConfigureAwait(false) == 1;
    }

    /// <summary>
    /// 检测锁定的表是否存在，不存在则初始化表
    /// </summary>
    public void Init()
    {
        // 验证 schema 和 table 名称，防止 SQL 注入
        if (!IsValidIdentifier(_schema) || !IsValidIdentifier(_table))
        {
            throw new ArgumentException("Schema 或 table 名称包含非法字符");
        }

        var sql = $@"CREATE SCHEMA IF NOT EXISTS {_schema};
                        CREATE TABLE IF NOT EXISTS {_schema}.{_table}
                        (
	                        key TEXT NOT NULL CONSTRAINT {_table}_pk PRIMARY KEY,
	                        value TEXT NOT NULL,
	                        expire_time TIMESTAMP WITHOUT TIME ZONE NOT NULL
                        );";
        using var connection = new NpgsqlConnection(_connectionString);
        connection.Open();
        connection.Execute(sql);
    }

    /// <summary>
    /// 验证标识符是否合法，防止 SQL 注入
    /// </summary>
    /// <param name="identifier">要验证的标识符</param>
    /// <returns>合法返回 true，否则返回 false</returns>
    private static bool IsValidIdentifier(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
            return false;

        // PostgreSQL 标识符规则：只能包含字母、数字、下划线，且不能以数字开头
        // 同时限制长度和防止关键字
        if (identifier.Length > 63)
            return false;

        return identifier.All(c => char.IsLetterOrDigit(c) || c == '_') && !char.IsDigit(identifier[0]);
    }
}