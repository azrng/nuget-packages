using Azrng.Core.Model;
using Azrng.DataAccess.Validation;
using Microsoft.Data.SqlClient;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public class SqlServerDbHelper : DbHelperBase
    {
        public SqlServerDbHelper(string connectionString) : base(connectionString) { }

        public SqlServerDbHelper(DataSourceConfig dataSourceConfig) : base(dataSourceConfig)
        {
            ConnectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.SqlServer, dataSourceConfig);
        }

        protected override DbConnection GetConnection()
        {
            return new SqlConnection(ConnectionString);
        }

        public override Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true)
            => QueryArrayAsync(sql, parameters, header, null);

        public override DbParameter SetParameter(string key, object value)
        {
            return new SqlParameter($"@{key}", value);
        }

        public override string BuildSplitPageSql(
            string sourceSql,
            int pageIndex,
            int pageSize,
            string? orderColumn = null,
            string? orderDirection = null)
        {
            var offset = SqlPaginationValidator.GetOffset(pageIndex, pageSize);

            var orderData = "(SELECT NULL)";
            var normalizedOrderColumn = SqlPaginationValidator.NormalizeOrderColumn(orderColumn);
            var normalizedOrderDirection = SqlPaginationValidator.NormalizeOrderDirection(orderDirection);
            if (normalizedOrderColumn.IsNotNullOrWhiteSpace() && normalizedOrderDirection.IsNotNullOrWhiteSpace())
            {
                orderData = $"{normalizedOrderColumn} {normalizedOrderDirection}";
            }

            var sql = $"SELECT *, ROW_NUMBER() OVER (ORDER BY {orderData}) AS RowNumber FROM ({sourceSql}) t";
            return $"SELECT * FROM ({sql}) t2 WHERE RowNumber BETWEEN {offset + 1} AND {offset + pageSize}";
        }
    }
}