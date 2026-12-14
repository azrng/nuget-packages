using Azrng.Core.Model;
using Npgsql;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public class PostgresSqlDbHelper : DbHelperBase
    {
        public PostgresSqlDbHelper(string connectionString) : base(connectionString) { }

        public PostgresSqlDbHelper(DataSourceConfig dataSourceConfig) : base(dataSourceConfig)
        {
            ConnectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.PostgresSql, dataSourceConfig);
        }

        protected override DbConnection GetConnection()
        {
            return new NpgsqlConnection(ConnectionString);
        }

        public override Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true)
            => QueryArrayAsync(sql, parameters, header, null);

        public override DbParameter SetParameter(string key, object value)
        {
            return new NpgsqlParameter($"@{key}", value);
        }
    }
}