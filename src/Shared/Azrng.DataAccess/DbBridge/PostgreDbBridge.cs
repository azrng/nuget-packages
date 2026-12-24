using Azrng.Core.Model;
using Azrng.DataAccess.Helper;

namespace Azrng.DataAccess.DbBridge
{
    public class PostgreBasicDbBridge : BasicDbBridge
    {
        public PostgreBasicDbBridge(DataSourceConfig dataSourceConfig) : base(dataSourceConfig) { }

        public PostgreBasicDbBridge(string connectionString) : base(connectionString) { }

        public override Dictionary<string, string> QuerySqlMap =>
            new()
            {
                {
                    SystemOperatorConst.DbName,
                    @"SELECT datname
FROM pg_database
WHERE datistemplate = false
ORDER BY datname;"
                },
                {
                    SystemOperatorConst.SchemaName,
                    @"SELECT schema_name
FROM information_schema.schemata
WHERE schema_name !~ '^pg_'
  AND schema_name <> 'information_schema';"
                },
                {
                    SystemOperatorConst.SchemaInfo,
                    @"SELECT n.nspname AS SchemaName,
       pg_get_userbyid(n.nspowner) AS SchemaOwner,
       obj_description(n.oid, 'pg_namespace') AS SchemaComment
FROM pg_namespace n
WHERE n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
  AND has_schema_privilege(n.oid, 'USAGE');"
                },
                {
                    SystemOperatorConst.SchemaTableName,
                    @"SELECT n.nspname AS SchemaName, t.relname AS TableName,
       has_table_privilege(t.oid,'INSERT') AS CanInsert
FROM pg_class t JOIN pg_namespace n ON n.oid = t.relnamespace
WHERE t.relkind IN ('r','p') AND n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'
  AND has_schema_privilege(n.oid,'USAGE')
  AND (has_table_privilege(t.oid,'SELECT,INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER')
       OR has_any_column_privilege(t.oid,'SELECT,INSERT,UPDATE,REFERENCES'))
ORDER BY n.nspname, t.relname;"
                },
                { SystemOperatorConst.SchemaTableInfoList, TableQuery },
                { SystemOperatorConst.SchemaTableInfo, TableQuery + " AND t.relname = @table_name" },
                { SystemOperatorConst.TableColumn, ColumnQuery + " AND t.relname = @table_name ORDER BY a.attnum" },
                { SystemOperatorConst.SchemaColumn, ColumnQuery + " ORDER BY t.relname, a.attnum" },
                {
                    SystemOperatorConst.TablePrimary,
                    @"SELECT tc.table_name AS TableName,
       kcu.column_name AS ColumnName,
       tc.constraint_name AS ColumnConstraintName
FROM information_schema.table_constraints tc
JOIN information_schema.key_column_usage kcu
  ON tc.constraint_name = kcu.constraint_name
 AND tc.table_schema = kcu.table_schema
WHERE tc.constraint_type = 'PRIMARY KEY'
  AND tc.table_schema = @schema_name
  AND tc.table_name = @table_name;"
                },
                {
                    SystemOperatorConst.SchemaPrimary,
                    @"SELECT tc.table_name AS TableName,
       kcu.column_name AS ColumnName,
       tc.constraint_name AS ColumnConstraintName
FROM information_schema.table_constraints tc
JOIN information_schema.key_column_usage kcu
  ON tc.constraint_name = kcu.constraint_name
 AND tc.table_schema = kcu.table_schema
WHERE tc.constraint_type = 'PRIMARY KEY'
  AND tc.table_schema = @schema_name;"
                },
                { SystemOperatorConst.TableForeign, ForeignQuery + " AND t.relname = @table_name ORDER BY k.conname, pos.i" },
                { SystemOperatorConst.SchemaForeign, ForeignQuery + " ORDER BY t.relname, k.conname, pos.i" },
                {
                    SystemOperatorConst.TableIndex,
                    @"SELECT e.relname AS TableName,
       a.indexname AS IndexName,
       a.indexdef AS Indexdef,
       c.indisunique AS Indisunique,
       c.indisprimary AS Indisprimary,
       d.description AS Description,
       g.attname AS ColumnName,
       g.attnum AS IndexPostion,
       CASE WHEN c.indoption::text = '0' THEN 'ASC' ELSE 'DESC' END AS IndexSort
FROM pg_am b
LEFT JOIN pg_class f ON b.oid = f.relam
LEFT JOIN pg_stat_all_indexes e ON f.oid = e.indexrelid
LEFT JOIN pg_index c ON e.indexrelid = c.indexrelid
LEFT JOIN pg_description d ON c.indexrelid = d.objoid
LEFT JOIN pg_attribute g ON f.oid = g.attrelid,
     pg_indexes a
WHERE a.schemaname = e.schemaname
  AND a.tablename = e.relname
  AND a.indexname = e.indexrelname
  AND e.schemaname = @schema_name
  AND e.relname = @table_name;"
                },
                {
                    SystemOperatorConst.SchemaIndex,
                    @"SELECT e.relname AS TableName,
       a.indexname AS IndexName,
       a.indexdef AS Indexdef,
       c.indisunique AS Indisunique,
       c.indisprimary AS Indisprimary,
       d.description AS Description,
       g.attname AS ColumnName,
       g.attnum AS IndexPostion,
       CASE WHEN c.indoption::text = '0' THEN 'ASC' ELSE 'DESC' END AS IndexSort
FROM pg_am b
LEFT JOIN pg_class f ON b.oid = f.relam
LEFT JOIN pg_stat_all_indexes e ON f.oid = e.indexrelid
LEFT JOIN pg_index c ON e.indexrelid = c.indexrelid
LEFT JOIN pg_description d ON c.indexrelid = d.objoid
LEFT JOIN pg_attribute g ON f.oid = g.attrelid,
     pg_indexes a
WHERE a.schemaname = e.schemaname
  AND a.tablename = e.relname
  AND a.indexname = e.indexrelname
  AND e.schemaname = @schema_name;"
                },
                { SystemOperatorConst.DbView, ViewQuery + " AND n.nspname !~ '^pg_' AND n.nspname <> 'information_schema'" },
                { SystemOperatorConst.SchemaView, ViewQuery + " AND n.nspname = @schema_name" },
                { SystemOperatorConst.SchemaRoutine, RoutineQuery + " ORDER BY p.proname, p.oid" },
                { SystemOperatorConst.RoutineOverloads, RoutineDefinitionQuery },
                {
                    SystemOperatorConst.SchemaProc,
                    @"SELECT proname AS ProcName,
       COALESCE(pg_get_function_arguments(a.oid), '') AS InputParam,
       COALESCE(pg_get_function_result(a.oid), '') AS OutputParam,
       CASE WHEN a.prokind = 'a' THEN format('AGGREGATE %I(%s)', a.proname, pg_get_function_arguments(a.oid))
            ELSE pg_get_functiondef(a.oid) END AS ProcDefinition,
       obj_description(a.oid, 'pg_proc') AS ProcDescription
FROM pg_proc a
INNER JOIN pg_namespace d ON a.pronamespace = d.oid AND d.nspname = @schema_name
WHERE a.proname !~ '^pg_';"
                },
                {
                    SystemOperatorConst.DbProc,
                    @"SELECT n.nspname AS SchemaName,
       a.proname AS ProcName,
       COALESCE(pg_get_function_arguments(a.oid), '') AS InputParam,
       COALESCE(pg_get_function_result(a.oid), '') AS OutputParam,
       obj_description(a.oid, 'pg_proc') AS ProcDescription,
       CASE WHEN a.prokind = 'a' THEN format('AGGREGATE %I(%s)', a.proname, pg_get_function_arguments(a.oid))
            ELSE pg_get_functiondef(a.oid) END AS ProcDefinition
FROM pg_proc a
INNER JOIN pg_namespace n ON n.oid = a.pronamespace
WHERE n.nspname NOT IN ('pg_catalog', 'information_schema');"
                }
            };

        private const string TableQuery = """
            SELECT t.oid AS TableId, t.relname AS TableName, obj_description(t.oid, 'pg_class') AS TableComment,
                   CASE WHEN t.reltuples >= 0 AND t.reltuples::numeric <= 9223372036854775807
                        THEN t.reltuples::bigint END AS RowEstimate,
                   has_schema_privilege(n.oid, 'USAGE') AND has_table_privilege(t.oid, 'INSERT') AS CanInsert
            FROM pg_class t JOIN pg_namespace n ON n.oid = t.relnamespace
            WHERE n.nspname = @schema_name AND t.relkind IN ('r','p')
            """;

        // 物化视图不在 information_schema.columns 中，保留列目录里的类型和顺序。
        private const string ColumnQuery = """
            SELECT t.relname AS TableName, a.attname AS ColumnName, a.attnum AS RowNumber,
                   format_type(a.atttypid,a.atttypmod) AS NativeType,
                   coalesce(c.data_type,format_type(a.atttypid,a.atttypmod)) AS ColumnType,
                   CASE WHEN c.numeric_precision IS NOT NULL THEN
                          CASE WHEN c.numeric_scale <= 0 THEN c.numeric_precision::text
                               ELSE concat_ws(',',c.numeric_precision,c.numeric_scale) END
                        ELSE coalesce(c.datetime_precision,c.interval_precision,c.character_maximum_length)::text
                   END AS ColumnLength,
                   c.column_default AS ColumnDefault,
                   (a.attidentity <> '' OR coalesce(c.column_default LIKE 'nextval(%', false)) AS IsIdentity,
                   CASE WHEN a.attidentity = 'a' THEN 'IdentityAlways'
                        WHEN a.attidentity = 'd' THEN 'IdentityByDefault'
                        WHEN a.attgenerated = 'v' THEN 'Virtual'
                        WHEN a.attgenerated = 's' THEN 'Stored'
                        WHEN c.column_default LIKE 'nextval(%' THEN 'Sequence'
                        WHEN c.column_default IS NOT NULL THEN 'Default' ELSE 'None' END AS GenerationKind,
                   coalesce(c.generation_expression,c.column_default) AS GenerationExpression,
                   t.relkind <> 'm' AND a.attgenerated = '' AND a.attidentity <> 'a' AS IsInsertable,
                   t.relkind <> 'm' AND a.attgenerated = '' AND a.attidentity <> 'a' AS IsUpdatable,
                   col_description(t.oid,a.attnum) AS ColumnComment, NOT a.attnotnull AS IsNull,
                   coalesce(pk.present,false) AS IsPrimaryKey, pk.present AS IsPrimaryKeyUnique,
                   EXISTS (SELECT 1 FROM pg_index i WHERE i.indrelid=t.oid AND i.indisunique AND i.indisvalid
                           AND i.indpred IS NULL AND i.indnkeyatts=1 AND i.indkey[0]=a.attnum) AS IsUnique,
                   EXISTS (SELECT 1 FROM pg_constraint fk WHERE fk.conrelid=t.oid
                           AND fk.contype='f' AND a.attnum=ANY(fk.conkey)) AS IsForeignKey
            FROM pg_class t
            JOIN pg_namespace n ON n.oid=t.relnamespace
            JOIN pg_attribute a ON a.attrelid=t.oid AND a.attnum>0 AND NOT a.attisdropped
            LEFT JOIN information_schema.columns c
              ON c.table_schema=n.nspname AND c.table_name=t.relname AND c.column_name=a.attname
            LEFT JOIN LATERAL (SELECT true AS present FROM pg_constraint k
                               WHERE k.conrelid=t.oid AND k.contype='p' AND a.attnum=ANY(k.conkey)) pk ON true
            WHERE n.nspname=@schema_name
              AND (c.column_name IS NOT NULL OR (t.relkind='m' AND has_table_privilege(t.oid,'SELECT')))
            """;

        // 通过约束 OID 和相同的数组位置成对取列，防止同名外键及多列外键相互串行。
        private const string ForeignQuery = """
            SELECT t.relname AS TableName, a.attname AS ColumnName, k.conname AS ColumnConstraintName,
                   pn.nspname AS ForeignSchemaName, p.relname AS ForeignTableName, pa.attname AS ForeignColumnName
            FROM pg_constraint k
            JOIN pg_class t ON t.oid=k.conrelid
            JOIN pg_namespace n ON n.oid=t.relnamespace
            JOIN pg_class p ON p.oid=k.confrelid
            JOIN pg_namespace pn ON pn.oid=p.relnamespace
            CROSS JOIN LATERAL generate_subscripts(k.conkey,1) pos(i)
            JOIN pg_attribute a ON a.attrelid=t.oid AND a.attnum=k.conkey[pos.i]
            JOIN pg_attribute pa ON pa.attrelid=p.oid AND pa.attnum=k.confkey[pos.i]
            WHERE k.contype='f' AND n.nspname=@schema_name
            """;

        private const string ViewQuery = """
            SELECT t.relname AS ViewName, pg_get_userbyid(t.relowner) AS ViewOwner, t.relkind='m' AS IsMaterialized,
                   obj_description(t.oid,'pg_class') AS ViewDescription, pg_get_viewdef(t.oid,true) AS ViewDefinition
            FROM pg_class t JOIN pg_namespace n ON n.oid=t.relnamespace
            WHERE t.relkind IN ('v','m')
            """;

        // 只在请求某个名称时反编译定义，聚合例程不支持 pg_get_functiondef。
        private const string RoutineQuery = """
            SELECT n.nspname AS SchemaName, p.proname AS RoutineName,
                   CASE p.prokind WHEN 'a' THEN 'AGGREGATE' WHEN 'p' THEN 'PROCEDURE'
                        WHEN 'w' THEN 'WINDOW' ELSE 'FUNCTION' END AS RoutineType,
                   pg_get_function_arguments(p.oid) AS InputParam, pg_get_function_result(p.oid) AS OutputParam,
                   obj_description(p.oid,'pg_proc') AS RoutineDescription, p.oid
            FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace
            WHERE n.nspname=@schema_name AND p.proname !~ '^pg_'
            """;

        private const string RoutineDefinitionQuery = """
            SELECT r.*, CASE WHEN r.RoutineType='AGGREGATE' THEN format('AGGREGATE %I.%I(%s)',r.SchemaName,r.RoutineName,r.InputParam)
                             ELSE pg_get_functiondef(r.oid) END AS RoutineDefinition
            FROM (
            """ + RoutineQuery + " AND p.proname=@routine_name) r ORDER BY r.oid";

        public override DatabaseType DatabaseType => DatabaseType.PostgresSql;

        private IDbHelper? _dbHelper;

        public override IDbHelper DbHelper =>
            _dbHelper ??= HasConnectionString
                ? new PostgresSqlDbHelper(ConnectionString)
                : new PostgresSqlDbHelper(DataSourceConfig);
    }
}
