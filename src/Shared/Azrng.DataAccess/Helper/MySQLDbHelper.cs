using Azrng.Core.Model;
using Azrng.DataAccess.Validation;
using MySqlConnector;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public class MySqlDbHelper : DbHelperBase
    {
        public MySqlDbHelper(string connectionString) : base(connectionString) { }

        public MySqlDbHelper(DataSourceConfig dataSourceConfig) : base(dataSourceConfig)
        {
            ConnectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.MySql, dataSourceConfig);
        }

        protected override DbConnection GetConnection()
        {
            return new MySqlConnection(ConnectionString);
        }

        public override Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true)
            => QueryArrayAsync(sql, parameters, header, null);

        public override DbParameter SetParameter(string key, object value)
        {
            return new MySqlParameter($"@{key}", value);
        }

        public override string BuildSplitPageSql(
            string sourceSql,
            int pageIndex,
            int pageSize,
            string? orderColumn = null,
            string? orderDirection = null)
        {
            var offset = SqlPaginationValidator.GetOffset(pageIndex, pageSize);

            var normalizedOrderColumn = SqlPaginationValidator.NormalizeOrderColumn(orderColumn);
            var normalizedOrderDirection = SqlPaginationValidator.NormalizeOrderDirection(orderDirection);
            if (normalizedOrderColumn.IsNotNullOrWhiteSpace() && normalizedOrderDirection.IsNotNullOrWhiteSpace())
            {
                sourceSql += $" ORDER BY {normalizedOrderColumn} {normalizedOrderDirection}";
            }

            sourceSql += $" LIMIT {pageSize} OFFSET {offset}";
            return sourceSql;
        }
    }
}