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

        public async Task<bool> ConnectionTestAsync()
        {
            try
            {
                await using var conn = GetConnection();
                await conn.OpenAsync();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private async Task<T?> QueryFirstBaseAsync<T>(string sql, object? parameter, bool orDefault)
        {
            await using var conn = GetConnection();
            return orDefault
                ? await conn.QueryFirstOrDefaultAsync<T>(sql, parameter)
                : await conn.QueryFirstAsync<T>(sql, parameter);
        }

        public Task<T?> QueryFirstAsync<T>(string sql, object? parameter = null) => QueryFirstBaseAsync<T>(sql, parameter, false);

        public Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameter = null) => QueryFirstBaseAsync<T>(sql, parameter, true);

        public abstract Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true);

        private protected virtual object ReadArrayValue(DbDataReader reader, int index) => reader[index];

        /// <inheritdoc/>
        public virtual async Task<object[][]> QueryArrayAsync(string sql, object? parameters, bool header, int? commandTimeout,
            CancellationToken cancellationToken = default)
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

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = new object[reader.FieldCount];
                for (var i = 0; i < row.Length; i++)
                    row[i] = ReadArrayValue(reader, i);
                rows.Add(row);
            }

            return rows.ToArray();
        }

        public async Task<T?> QueryScalarAsync<T>(string sql, object? parameter = null)
        {
            await using var conn = GetConnection();
            return await conn.ExecuteScalarAsync<T>(sql, parameter);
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

        public virtual async Task<int> GetDataCountAsync(string sourceSql, object? param = null)
        {
            var countSql = BuildDataCountSql(sourceSql);
            return await QueryScalarAsync<int>(countSql, param);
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
