using Azrng.DataAccess.Validation;
using Dapper;
using System;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public abstract class DbHelperBase : IDbHelper
    {
        protected DbHelperBase(string connectionString)
        {
            ConnectionString = connectionString;
            DataSourceConfig = new DataSourceConfig();
        }

        protected DbHelperBase(DataSourceConfig dataSourceConfig)
        {
            DataSourceConfig = dataSourceConfig;
        }

        /// <summary>
        /// 数据源配置
        /// </summary>
        public DataSourceConfig DataSourceConfig { get; private set; }

        /// <summary>
        /// 连接字符串
        /// </summary>
        public string ConnectionString { get; protected set; } = string.Empty;

        /// <summary>
        /// 脱敏后的连接字符串
        /// </summary>
        public string MaskedConnectionString => DataSourceConnectionStringBuilder.MaskConnectionString(ConnectionString);

        /// <summary>
        /// 获取数据库连接（由子类实现）
        /// </summary>
        protected abstract DbConnection GetConnection();

        public Task<bool> ConnectionTestAsync() => ConnectionTestAsync(default);

        /// <inheritdoc/>
        public async Task<bool> ConnectionTestAsync(CancellationToken cancellationToken)
        {
            try
            {
                await using var conn = await OpenSessionAsync(cancellationToken);
                return true;
            }
            catch (Exception)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return false;
            }
        }

        /// <inheritdoc/>
        public async Task<DbConnection> OpenSessionAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var conn = GetConnection();
            Task? opening = null;
            try
            {
                opening = conn.OpenAsync(cancellationToken);
                await opening.WaitAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                return conn;
            }
            catch (OperationCanceledException) when (opening is { IsCompleted: false })
            {
                // 部分驱动在握手阶段忽略取消。先结束调用方等待，避免并发释放正在打开的连接。
                _ = DisposeAfterOpenAsync(conn, opening);
                throw;
            }
            catch
            {
                await conn.DisposeAsync();
                throw;
            }
        }

        private static async Task DisposeAfterOpenAsync(DbConnection conn, Task opening)
        {
            await opening.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await conn.DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        public Task<T?> QueryFirstAsync<T>(string sql, object? parameter = null)
            => QueryFirstAsync<T>(sql, parameter, null);

        /// <inheritdoc/>
        public async Task<T?> QueryFirstAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var conn = GetConnection();
            var command = new CommandDefinition(sql, parameter, commandTimeout: commandTimeout, cancellationToken: cancellationToken);
            return await conn.QueryFirstAsync<T>(command);
        }

        public Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameter = null)
            => QueryFirstOrDefaultAsync<T>(sql, parameter, null);

        /// <inheritdoc/>
        public async Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var conn = GetConnection();
            var command = new CommandDefinition(sql, parameter, commandTimeout: commandTimeout, cancellationToken: cancellationToken);
            return await conn.QueryFirstOrDefaultAsync<T>(command);
        }

        public abstract Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true);

        private protected virtual object ReadArrayValue(DbDataReader reader, int index) => reader[index];

        /// <inheritdoc/>
        public virtual async Task<object[][]> QueryArrayAsync(string sql, object? parameters, bool header, int? commandTimeout,
            CancellationToken cancellationToken = default)
            => (await ReadArrayAsync(sql, parameters, header, null, commandTimeout, cancellationToken)).Rows;

        /// <inheritdoc/>
        public async Task<ArrayQueryResult> QueryArrayLimitedAsync(string sql, int maxFetchRows, object? parameters = null,
            bool header = true, int? commandTimeout = null, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFetchRows);
            return await ReadArrayAsync(sql, parameters, header, maxFetchRows, commandTimeout, cancellationToken);
        }

        private async Task<ArrayQueryResult> ReadArrayAsync(string sql, object? parameters, bool header,
            int? maxFetchRows, int? commandTimeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var conn = GetConnection();
            var command = new CommandDefinition(sql, parameters, commandTimeout: commandTimeout, cancellationToken: cancellationToken);
            await using var reader = await conn.ExecuteReaderAsync(command).ConfigureAwait(false);
            var rows = new List<object[]>();
            if (header)
            {
                var columns = new string[reader.FieldCount];
                for (var i = 0; i < columns.Length; i++)
                    columns[i] = reader.GetName(i);
                rows.Add(columns);
            }

            var dataRows = 0;
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // 只有实际读到第 N+1 行才能判定截断，额外一行不分配结果数组。
                if (dataRows == maxFetchRows)
                    return new ArrayQueryResult(rows.ToArray(), true);

                var row = new object[reader.FieldCount];
                for (var i = 0; i < row.Length; i++)
                    row[i] = ReadArrayValue(reader, i);
                rows.Add(row);
                dataRows++;
            }

            return new ArrayQueryResult(rows.ToArray(), false);
        }

        public Task<T?> QueryScalarAsync<T>(string sql, object? parameter = null)
            => QueryScalarAsync<T>(sql, parameter, null);

        /// <inheritdoc/>
        public async Task<T?> QueryScalarAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var conn = GetConnection();
            var command = new CommandDefinition(sql, parameter, commandTimeout: commandTimeout, cancellationToken: cancellationToken);
            return await conn.ExecuteScalarAsync<T>(command);
        }

        public Task<int> ExecuteAsync(string sql, object? parameter = null)
            => ExecuteAsync(sql, parameter, null);

        /// <inheritdoc/>
        public async Task<int> ExecuteAsync(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var conn = GetConnection();
            var command = new CommandDefinition(sql, parameter, commandTimeout: commandTimeout, cancellationToken: cancellationToken);
            return await conn.ExecuteAsync(command);
        }

        public Task<List<T>> QueryAsync<T>(string sql, object? parameter = null, int? commandTimeout = null)
            => QueryAsync<T>(sql, parameter, commandTimeout, default);

        /// <inheritdoc/>
        public async Task<List<T>> QueryAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var conn = GetConnection();
            var command = new CommandDefinition(sql, parameter, commandTimeout: commandTimeout, cancellationToken: cancellationToken);
            return (await conn.QueryAsync<T>(command)).AsList();
        }

        public virtual Task<int> GetDataCountAsync(string sourceSql, object? param = null)
            => GetDataCountAsync(sourceSql, param, null);

        /// <inheritdoc/>
        public virtual async Task<int> GetDataCountAsync(string sourceSql, object? param, int? commandTimeout, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var countSql = BuildDataCountSql(sourceSql);
            return await QueryScalarAsync<int>(countSql, param, commandTimeout, cancellationToken);
        }

        public abstract DbParameter SetParameter(string key, object value);

        public virtual string BuildDataCountSql(string sourceSql) => $"select count(*) from ({sourceSql}) ret";

        public Task<IEnumerable<T>> GetSplitPageDataAsync<T>(
            string sourceSql,
            int pageIndex,
            int pageSize,
            object? param = null,
            string? orderColumn = null,
            string? orderDirection = null,
            int? commandTimeout = null)
            => GetSplitPageDataAsync<T>(sourceSql, pageIndex, pageSize, param, orderColumn, orderDirection, commandTimeout, default);

        /// <inheritdoc/>
        public async Task<IEnumerable<T>> GetSplitPageDataAsync<T>(string sourceSql, int pageIndex, int pageSize,
            object? param, string? orderColumn, string? orderDirection, int? commandTimeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var dataSql = BuildSplitPageSql(sourceSql, pageIndex, pageSize, orderColumn, orderDirection);
            return await QueryAsync<T>(dataSql, param, commandTimeout, cancellationToken);
        }

        public virtual string BuildSplitPageSql(
            string sourceSql,
            int pageIndex,
            int pageSize,
            string? orderColumn = null,
            string? orderDirection = null)
        {
            var offset = SqlPaginationValidator.GetOffset(pageIndex, pageSize);

            var normalizedOrderColumn = SqlPaginationValidator.NormalizeOrderColumn(orderColumn);
            var normalizedOrderDirection = SqlPaginationValidator.NormalizeOrderDirection(orderDirection);
            if (!string.IsNullOrWhiteSpace(normalizedOrderColumn) && !string.IsNullOrWhiteSpace(normalizedOrderDirection))
            {
                sourceSql += $" order by {normalizedOrderColumn} {normalizedOrderDirection}";
            }

            sourceSql += $" limit {pageSize} offset {offset}";
            return sourceSql;
        }

        public virtual object? ConvertReaderValueObject(object? readerValue, Type readerValueType)
        {
            if (readerValue == null)
                return null;

            if (DataSourceConfig == null)
                return readerValue;

            if (readerValueType == typeof(DateTime))
            {
                if (DataSourceConfig.TimeIsUtc)
                {
                    var timeZone = TimeZoneInfo.FindSystemTimeZoneById(DataSourceConfig.TimeZoneId);
                    return TimeZoneInfo
                           .ConvertTimeFromUtc(Convert.ToDateTime(readerValue), timeZone)
                           .ToStandardString();
                }

                return readerValue.ToString()!.ToDateTime().ToStandardString();
            }

            if (DataSourceConfig.DecimalIsTwo &&
                (readerValueType == typeof(decimal) ||
                 readerValueType == typeof(double) ||
                 readerValueType == typeof(float)))
            {
                return Math.Round(Convert.ToDouble(readerValue), 2);
            }

            return readerValue;
        }
    }
}
