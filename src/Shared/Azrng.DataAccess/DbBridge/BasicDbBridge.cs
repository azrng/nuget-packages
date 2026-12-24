using Azrng.Core.Model;
using Azrng.DataAccess.Dto;
using System;
using System.Linq;

namespace Azrng.DataAccess.DbBridge
{
    /// <summary>
    /// 基础数据库操作
    /// </summary>
    public abstract partial class BasicDbBridge : IBasicDbBridge
    {
        protected BasicDbBridge(string connectionString)
        {
            ConnectionString = connectionString;
            DataSourceConfig = new DataSourceConfig();
        }

        protected BasicDbBridge(DataSourceConfig dataSourceConfig)
        {
            DataSourceConfig = dataSourceConfig;
        }

        public abstract Dictionary<string, string> QuerySqlMap { get; }

        public string ConnectionString { get; private set; } = string.Empty;

        public abstract DatabaseType DatabaseType { get; }

        public abstract IDbHelper DbHelper { get; }

        protected DataSourceConfig DataSourceConfig { get; private set; }

        protected bool HasConnectionString => !string.IsNullOrWhiteSpace(ConnectionString);

        public virtual Task<List<string>> GetSchemaNameListAsync()
            => GetSchemaNameListAsync(CancellationToken.None);

        public virtual async Task<List<string>> GetSchemaNameListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaName);
            return await QueryMetadataAsync<string>(sql, null, cancellationToken);
        }

        public virtual Task<List<string>> GetDatabaseNameListAsync()
            => GetDatabaseNameListAsync(CancellationToken.None);

        public virtual async Task<List<string>> GetDatabaseNameListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.DbName);
            if (string.IsNullOrWhiteSpace(sql))
                throw new NotSupportedException("Current database bridge does not support database list metadata.");

            return await QueryMetadataAsync<string>(sql, null, cancellationToken);
        }

        public Task<List<GetSchemaListDto>> GetSchemaListAsync()
            => GetSchemaListAsync(CancellationToken.None);

        public async Task<List<GetSchemaListDto>> GetSchemaListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaInfo);
            return await QueryMetadataAsync<GetSchemaListDto>(sql, null, cancellationToken);
        }

        public Task<List<SchemaTableDto>> GetTableNameListAsync()
            => GetTableNameListAsync(CancellationToken.None);

        public async Task<List<SchemaTableDto>> GetTableNameListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaTableName);
            var result = await QueryMetadataAsync<SchemaTableDto>(sql, null, cancellationToken);
            return result.OrderBy(x => x.TableName).ToList();
        }

        public Task<List<GetTableInfoBySchemaDto>> GetTableInfoListAsync(string schemaName)
            => GetTableInfoListAsync(schemaName, CancellationToken.None);

        public async Task<List<GetTableInfoBySchemaDto>> GetTableInfoListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaTableInfoList);
            var result = await QueryMetadataAsync<GetTableInfoBySchemaDto>(sql, new { schema_name = schemaName }, cancellationToken);
            return result.OrderBy(x => x.TableName).ToList();
        }

        public Task<GetTableInfoBySchemaDto?> GetTableInfoAsync(string schemaName, string tableName)
            => GetTableInfoAsync(schemaName, tableName, CancellationToken.None);

        public async Task<GetTableInfoBySchemaDto?> GetTableInfoAsync(string schemaName, string tableName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaTableInfo);
            return await QueryMetadataRowAsync<GetTableInfoBySchemaDto>(
                sql,
                new { schema_name = schemaName, table_name = tableName }, cancellationToken);
        }

        public Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName, string tableName)
            => GetColumnListAsync(schemaName, tableName, CancellationToken.None);

        public async Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.TableColumn);
            return await QueryMetadataAsync<ColumnInfoDto>(sql, new { schema_name = schemaName, table_name = tableName }, cancellationToken);
        }

        public Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName)
            => GetColumnListAsync(schemaName, CancellationToken.None);

        public async Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaColumn);
            return await QueryMetadataAsync<ColumnInfoDto>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName, string tableName)
            => GetPrimaryListAsync(schemaName, tableName, CancellationToken.None);

        public async Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.TablePrimary);
            return await QueryMetadataAsync<PrimaryModel>(sql, new { schema_name = schemaName, table_name = tableName }, cancellationToken);
        }

        public Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName)
            => GetPrimaryListAsync(schemaName, CancellationToken.None);

        public async Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaPrimary);
            return await QueryMetadataAsync<PrimaryModel>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public Task<List<ForeignModel>> GetForeignListAsync(string schemaName, string tableName)
            => GetForeignListAsync(schemaName, tableName, CancellationToken.None);

        public async Task<List<ForeignModel>> GetForeignListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.TableForeign);
            return await QueryMetadataAsync<ForeignModel>(sql, new { schema_name = schemaName, table_name = tableName }, cancellationToken);
        }

        public Task<List<ForeignModel>> GetForeignListAsync(string schemaName)
            => GetForeignListAsync(schemaName, CancellationToken.None);

        public async Task<List<ForeignModel>> GetForeignListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaForeign);
            return await QueryMetadataAsync<ForeignModel>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public Task<List<IndexModel>> GetIndexListAsync(string schemaName, string tableName)
            => GetIndexListAsync(schemaName, tableName, CancellationToken.None);

        public async Task<List<IndexModel>> GetIndexListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.TableIndex);
            return await QueryMetadataAsync<IndexModel>(sql, new { schema_name = schemaName, table_name = tableName }, cancellationToken);
        }

        public Task<List<IndexModel>> GetIndexListAsync(string schemaName)
            => GetIndexListAsync(schemaName, CancellationToken.None);

        public async Task<List<IndexModel>> GetIndexListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.SchemaIndex);
            return await QueryMetadataAsync<IndexModel>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public Task<List<ViewModel>> GetViewListAsync()
            => GetViewListAsync(CancellationToken.None);

        public async Task<List<ViewModel>> GetViewListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.DbView);
            if (string.IsNullOrWhiteSpace(sql))
                throw new NotSupportedException("该数据库类型暂不支持该方法");

            return await QueryMetadataAsync<ViewModel>(sql, null, cancellationToken);
        }

        public Task<List<ViewModel>> GetSchemaViewListAsync(string schemaName)
            => GetSchemaViewListAsync(schemaName, CancellationToken.None);

        public async Task<List<ViewModel>> GetSchemaViewListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.SchemaView);
            if (string.IsNullOrWhiteSpace(sql))
                throw new NotSupportedException("该数据库类型暂不支持该方法");

            return await QueryMetadataAsync<ViewModel>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public Task<ViewModel?> GetSchemaViewAsync(string schemaName, string viewName)
            => GetSchemaViewAsync(schemaName, viewName, CancellationToken.None);

        public async Task<ViewModel?> GetSchemaViewAsync(string schemaName, string viewName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var views = await GetSchemaViewListAsync(schemaName, cancellationToken);
            return views.FirstOrDefault(view => view.ViewName == viewName)
                ?? views.FirstOrDefault(view => string.Equals(view.ViewName, viewName, StringComparison.OrdinalIgnoreCase));
        }

        public Task<List<DbProcModel>> GetProcListAsync()
            => GetProcListAsync(CancellationToken.None);

        public async Task<List<DbProcModel>> GetProcListAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.DbProc);
            if (string.IsNullOrWhiteSpace(sql))
                throw new NotSupportedException("该数据库类型暂不支持该方法");

            return await QueryMetadataAsync<DbProcModel>(sql, null, cancellationToken);
        }

        public Task<List<ProcModel>> GetSchemaProcListAsync(string schemaName)
            => GetSchemaProcListAsync(schemaName, CancellationToken.None);

        public async Task<List<ProcModel>> GetSchemaProcListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.SchemaProc);
            if (string.IsNullOrWhiteSpace(sql))
                throw new NotSupportedException("该数据库类型暂不支持该方法");

            return await QueryMetadataAsync<ProcModel>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public Task<List<RoutineModel>> GetSchemaRoutineListAsync(string schemaName)
            => GetSchemaRoutineListAsync(schemaName, CancellationToken.None);

        public async Task<List<RoutineModel>> GetSchemaRoutineListAsync(string schemaName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.SchemaRoutine);
            if (string.IsNullOrWhiteSpace(sql))
                throw new NotSupportedException("当前数据库未提供例程元数据。");

            return await QueryMetadataAsync<RoutineModel>(sql, new { schema_name = schemaName }, cancellationToken);
        }

        public async Task<List<RoutineModel>> GetSchemaRoutineOverloadsAsync(string schemaName, string routineName, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetRequiredSql(SystemOperatorConst.RoutineOverloads);
            return await QueryMetadataAsync<RoutineModel>(sql, new { schema_name = schemaName, routine_name = routineName }, cancellationToken);
        }

        public Task<RoutineModel?> GetSchemaRoutineAsync(string schemaName, string routineName)
            => GetSchemaRoutineAsync(schemaName, routineName, CancellationToken.None);

        public async Task<RoutineModel?> GetSchemaRoutineAsync(string schemaName, string routineName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (GetOptionalSql(SystemOperatorConst.RoutineOverloads) != null)
                return (await GetSchemaRoutineOverloadsAsync(schemaName, routineName, cancellationToken)).FirstOrDefault();

            var routineSql = GetOptionalSql(SystemOperatorConst.SchemaRoutine);
            if (!string.IsNullOrWhiteSpace(routineSql))
            {
                var routines = await QueryMetadataAsync<RoutineModel>(routineSql, new { schema_name = schemaName }, cancellationToken);
                return routines.FirstOrDefault(routine =>
                    string.Equals(routine.RoutineName, routineName, StringComparison.OrdinalIgnoreCase));
            }

            var procSql = GetOptionalSql(SystemOperatorConst.SchemaProc);
            if (!string.IsNullOrWhiteSpace(procSql))
            {
                var procedures = await QueryMetadataAsync<ProcModel>(procSql, new { schema_name = schemaName }, cancellationToken);
                var procedure = procedures.FirstOrDefault(proc =>
                    string.Equals(proc.ProcName, routineName, StringComparison.OrdinalIgnoreCase));

                if (procedure == null)
                {
                    return null;
                }

                return new RoutineModel
                {
                    SchemaName = schemaName,
                    RoutineName = procedure.ProcName,
                    RoutineType = "PROCEDURE",
                    InputParam = procedure.InputParam,
                    OutputParam = procedure.OutputParam,
                    RoutineDefinition = procedure.ProcDefinition,
                    RoutineDescription = procedure.ProcDescription
                };
            }

            throw new NotSupportedException("Current database bridge does not support routine metadata.");
        }

        public Task<TableTimestampDto?> GetTableTimestampAsync(string schemaName, string tableName)
            => GetTableTimestampAsync(schemaName, tableName, CancellationToken.None);

        public async Task<TableTimestampDto?> GetTableTimestampAsync(string schemaName, string tableName, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sql = GetOptionalSql(SystemOperatorConst.TableTimestamp);
            if (string.IsNullOrWhiteSpace(sql))
            {
                return null;
            }

            return await QueryMetadataRowAsync<TableTimestampDto>(sql, new
            {
                schema_name = schemaName,
                table_name = tableName
            }, cancellationToken);
        }

        // 旧版自定义 IDbHelper 可能只实现了没有令牌的签名。仅在确有取消需求时调用新入口。
        private Task<List<T>> QueryMetadataAsync<T>(string sql, object? args, CancellationToken cancellationToken)
            => cancellationToken.CanBeCanceled
                ? DbHelper.QueryAsync<T>(sql, args, null, cancellationToken)
                : DbHelper.QueryAsync<T>(sql, args);

        private Task<T?> QueryMetadataRowAsync<T>(string sql, object? args, CancellationToken cancellationToken)
            => cancellationToken.CanBeCanceled
                ? DbHelper.QueryFirstOrDefaultAsync<T>(sql, args, null, cancellationToken)
                : DbHelper.QueryFirstOrDefaultAsync<T>(sql, args);

        protected string GetRequiredSql(string key)
        {
            if (QuerySqlMap.TryGetValue(key, out var sql) && !string.IsNullOrWhiteSpace(sql))
            {
                return sql;
            }

            throw new NotSupportedException($"当前数据库桥接未实现 SQL Key: {key}");
        }

        protected string? GetOptionalSql(string key)
        {
            return QuerySqlMap.GetValueOrDefault(key);
        }
    }
}
