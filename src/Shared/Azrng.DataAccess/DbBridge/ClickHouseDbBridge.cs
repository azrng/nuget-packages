using Azrng.Core.Model;
using Azrng.DataAccess.Helper;

namespace Azrng.DataAccess.DbBridge
{
    public class ClickHouseBasicDbBridge : BasicDbBridge
    {
        public ClickHouseBasicDbBridge(string connectionString) : base(connectionString) { }

        public ClickHouseBasicDbBridge(DataSourceConfig dataSourceConfig) : base(dataSourceConfig) { }

        public override Dictionary<string, string> QuerySqlMap =>
            new()
            {
                { SystemOperatorConst.DbName, "SELECT name FROM system.databases;" },
                { SystemOperatorConst.SchemaName, "SELECT name AS Schema_name FROM system.databases;" },
                { SystemOperatorConst.SchemaInfo, "SELECT name AS SchemaName, NULL AS SchemaComment FROM system.databases;" },
                {
                    SystemOperatorConst.SchemaTableName,
                    @"SELECT database AS SchemaName,
       name AS TableName
FROM system.tables
WHERE NOT endsWith(engine, 'View');"
                },
                {
                    SystemOperatorConst.SchemaTableInfoList,
                    @"SELECT 0 AS TableId,
       name AS TableName,
       comment AS TableComment,
       accurateCastOrNull(total_rows, 'Int64') AS RowEstimate
FROM system.tables
WHERE NOT endsWith(engine, 'View') AND database = @schema_name;"
                },
                {
                    SystemOperatorConst.SchemaTableInfo,
                    @"SELECT 0 AS TableId,
       name AS TableName,
       comment AS TableComment,
       accurateCastOrNull(total_rows, 'Int64') AS RowEstimate
FROM system.tables
WHERE NOT endsWith(engine, 'View') AND database = @schema_name
  AND name = @table_name;"
                },
                {
                    SystemOperatorConst.TableColumn,
                    @"SELECT t.name AS TableName,
       c.name AS ColumnName,
       c.type AS ColumnType,
       c.type AS NativeType,
       FALSE AS IsUnique,
       nullIf(extract(c.type, '^(?:FixedString|String|Decimal)[(]([0-9]+)'), '') AS ColumnLength,
       c.default_expression AS ColumnDefault,
       c.comment AS ColumnComment,
       FALSE AS IsIdentity,
       multiIf(c.default_kind = '', 'None', c.default_kind = 'DEFAULT', 'Default',
               c.default_kind = 'ALIAS', 'Alias', c.default_kind = 'MATERIALIZED', 'Materialized',
               c.default_kind = 'EPHEMERAL', 'Ephemeral', 'Unknown') AS GenerationKind,
       nullIf(c.default_expression, '') AS GenerationExpression,
       c.default_kind IN ('', 'DEFAULT', 'EPHEMERAL') AS IsInsertable,
       c.default_kind IN ('', 'DEFAULT') AND NOT c.is_in_sorting_key AND NOT c.is_in_partition_key
           AND NOT c.is_in_primary_key AS IsUpdatable,
       if(c.is_in_primary_key, false, NULL) AS IsPrimaryKeyUnique,
       (startsWith(c.type, 'Nullable(') OR startsWith(c.type, 'LowCardinality(Nullable(')) AS IsNull,
       c.is_in_primary_key AS IsPrimaryKey,
       FALSE AS IsForeignKey,
       row_number() OVER (PARTITION BY t.name ORDER BY c.position) AS RowNumber
FROM system.tables t
JOIN system.columns c ON t.name = c.table AND t.database = c.database
WHERE t.database = @schema_name
  AND c.table = @table_name
ORDER BY t.name, c.position;"
                },
                {
                    SystemOperatorConst.SchemaColumn,
                    @"SELECT t.name AS TableName,
       c.name AS ColumnName,
       c.type AS ColumnType,
       c.type AS NativeType,
       FALSE AS IsUnique,
       nullIf(extract(c.type, '^(?:FixedString|String|Decimal)[(]([0-9]+)'), '') AS ColumnLength,
       c.default_expression AS ColumnDefault,
       c.comment AS ColumnComment,
       FALSE AS IsIdentity,
       multiIf(c.default_kind = '', 'None', c.default_kind = 'DEFAULT', 'Default',
               c.default_kind = 'ALIAS', 'Alias', c.default_kind = 'MATERIALIZED', 'Materialized',
               c.default_kind = 'EPHEMERAL', 'Ephemeral', 'Unknown') AS GenerationKind,
       nullIf(c.default_expression, '') AS GenerationExpression,
       c.default_kind IN ('', 'DEFAULT', 'EPHEMERAL') AS IsInsertable,
       c.default_kind IN ('', 'DEFAULT') AND NOT c.is_in_sorting_key AND NOT c.is_in_partition_key
           AND NOT c.is_in_primary_key AS IsUpdatable,
       if(c.is_in_primary_key, false, NULL) AS IsPrimaryKeyUnique,
       (startsWith(c.type, 'Nullable(') OR startsWith(c.type, 'LowCardinality(Nullable(')) AS IsNull,
       c.is_in_primary_key AS IsPrimaryKey,
       FALSE AS IsForeignKey,
       row_number() OVER (PARTITION BY t.name ORDER BY c.position) AS RowNumber
FROM system.tables t
JOIN system.columns c ON t.name = c.table AND t.database = c.database
WHERE t.database = @schema_name
ORDER BY t.name, c.position;"
                },
                {
                    SystemOperatorConst.TablePrimary,
                    @"SELECT c.table AS TableName,
       c.name AS ColumnName,
       'PRIMARY' AS ColumnConstraintName
FROM system.columns c
WHERE c.database = @schema_name
  AND c.table = @table_name
  AND c.is_in_primary_key = TRUE;"
                },
                {
                    SystemOperatorConst.SchemaPrimary,
                    @"SELECT c.table AS TableName,
       c.name AS ColumnName,
       'PRIMARY' AS ColumnConstraintName
FROM system.columns c
WHERE c.database = @schema_name
  AND c.is_in_primary_key = TRUE;"
                },
                {
                    SystemOperatorConst.TableForeign,
                    @"SELECT @table_name AS TableName,
       CAST(NULL AS Nullable(String)) AS ColumnName,
       CAST(NULL AS Nullable(String)) AS ColumnConstraintName,
       CAST(NULL AS Nullable(String)) AS ForeignSchemaName,
       CAST(NULL AS Nullable(String)) AS ForeignTableName,
       CAST(NULL AS Nullable(String)) AS ForeignColumnName
FROM system.one
WHERE 1 = 0;"
                },
                {
                    SystemOperatorConst.SchemaForeign,
                    @"SELECT CAST(NULL AS Nullable(String)) AS TableName,
       CAST(NULL AS Nullable(String)) AS ColumnName,
       CAST(NULL AS Nullable(String)) AS ColumnConstraintName,
       CAST(NULL AS Nullable(String)) AS ForeignSchemaName,
       CAST(NULL AS Nullable(String)) AS ForeignTableName,
       CAST(NULL AS Nullable(String)) AS ForeignColumnName
FROM system.one
WHERE 1 = 0;"
                },
                { SystemOperatorConst.TableIndex, IndexQuery + " AND table = @table_name" },
                { SystemOperatorConst.SchemaIndex, IndexQuery },
                { SystemOperatorConst.DbView, ViewQuery },
                { SystemOperatorConst.SchemaView, ViewQuery + " AND database = @schema_name" },
                { SystemOperatorConst.DbProc, string.Empty },
                { SystemOperatorConst.SchemaProc, string.Empty }
            };

        private const string IndexQuery = """
            SELECT table AS TableName, name AS IndexName, expr AS ColumnName,
                   concat('INDEX ', name, ' ', expr, ' TYPE ', type_full, ' GRANULARITY ', toString(granularity)) AS Indexdef,
                   false AS Indisunique, false AS Indisprimary
            FROM system.data_skipping_indices
            WHERE database = @schema_name
            """;

        private const string ViewQuery = """
            SELECT name AS ViewName, database AS ViewOwner, comment AS ViewDescription,
                   create_table_query AS ViewDefinition, engine = 'MaterializedView' AS IsMaterialized
            FROM system.tables
            WHERE endsWith(engine, 'View')
            """;

        public override DatabaseType DatabaseType => DatabaseType.ClickHouse;

        private IDbHelper? _dbHelper;

        public override IDbHelper DbHelper =>
            _dbHelper ??= HasConnectionString
                ? new ClickHouseDbHelper(ConnectionString)
                : new ClickHouseDbHelper(DataSourceConfig);
    }
}
