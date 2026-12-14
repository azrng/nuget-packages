using Azrng.Core.Model;
using Microsoft.Data.Sqlite;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public class SqliteDbHelper : DbHelperBase
    {
        public SqliteDbHelper(string connectionString) : base(connectionString) { }

        public SqliteDbHelper(DataSourceConfig dataSourceConfig) : base(dataSourceConfig)
        {
            ConnectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.Sqlite, dataSourceConfig);
        }

        protected override DbConnection GetConnection()
        {
            return new SqliteConnection(ConnectionString);
        }

        public override Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true)
            => QueryArrayAsync(sql, parameters, header, null);

        public override DbParameter SetParameter(string key, object value)
        {
            return new SqliteParameter($"@{key}", value);
        }
    }
}