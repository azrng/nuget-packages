using Azrng.Core.Model;
using Azrng.DataAccess.Validation;
using Oracle.ManagedDataAccess.Client;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public class OracleDbHelper : DbHelperBase
    {
        public OracleDbHelper(string connectionString) : base(connectionString) { }

        public OracleDbHelper(DataSourceConfig dataSourceConfig) : base(dataSourceConfig)
        {
            ConnectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.Oracle, dataSourceConfig);
        }

        protected override DbConnection GetConnection()
        {
            return new OracleConnection(ConnectionString);
        }

        public override Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true)
            => QueryArrayAsync(sql, parameters, header, null);

        public override DbParameter SetParameter(string key, object value)
        {
            return new OracleParameter($":{key}", value);
        }

        public override string BuildSplitPageSql(
            string sourceSql,
            int pageIndex,
            int pageSize,
            string? orderColumn = null,
            string? orderDirection = null)
        {
            var offset = SqlPaginationValidator.GetOffset(pageIndex, pageSize);

            var orderSql = " ORDER BY 1 ";
            var normalizedOrderColumn = SqlPaginationValidator.NormalizeOrderColumn(orderColumn);
            var normalizedOrderDirection = SqlPaginationValidator.NormalizeOrderDirection(orderDirection);
            if (normalizedOrderColumn.IsNotNullOrWhiteSpace() && normalizedOrderDirection.IsNotNullOrWhiteSpace())
            {
                orderSql = $" ORDER BY {normalizedOrderColumn} {normalizedOrderDirection}";
            }

            return
                $"SELECT * FROM (SELECT A.*, ROW_NUMBER() OVER ({orderSql}) Reserved_Field_RowNumber FROM ({sourceSql}) A) WHERE Reserved_Field_RowNumber > {offset} AND Reserved_Field_RowNumber <= {offset + pageSize}";
        }
    }
}