using Azrng.Core.Model;
using Azrng.DataAccess.Dto;

namespace Azrng.DataAccess
{
    /// <summary>
    /// 数据库系统操作
    /// </summary>
    public interface IBasicDbBridge
    {
        /// <summary>
        /// 数据库类型
        /// </summary>
        DatabaseType DatabaseType { get; }

        /// <summary>
        /// 数据库帮助类
        /// </summary>
        IDbHelper DbHelper { get; }

        /// <summary>
        /// 获取schema name列表
        /// </summary>
        /// <returns></returns>
        Task<List<string>> GetSchemaNameListAsync();

        /// <summary>列出架构名称，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<string>> GetSchemaNameListAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 获取数据库名列表
        /// </summary>
        /// <returns></returns>
        Task<List<string>> GetDatabaseNameListAsync();

        /// <summary>列出数据库名称，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<string>> GetDatabaseNameListAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 获取schema信息列表
        /// </summary>
        /// <returns></returns>
        Task<List<GetSchemaListDto>> GetSchemaListAsync();

        /// <summary>列出架构信息，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<GetSchemaListDto>> GetSchemaListAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 获取表列表
        /// </summary>
        /// <returns></returns>
        Task<List<SchemaTableDto>> GetTableNameListAsync();

        /// <summary>列出表名称，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<SchemaTableDto>> GetTableNameListAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 获取表信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<GetTableInfoBySchemaDto>> GetTableInfoListAsync(string schemaName);

        /// <summary>列出架构下的表，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<GetTableInfoBySchemaDto>> GetTableInfoListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询表信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="tableName"></param>
        /// <returns></returns>
        Task<GetTableInfoBySchemaDto?> GetTableInfoAsync(string schemaName, string tableName);

        /// <summary>查询指定表，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<GetTableInfoBySchemaDto?> GetTableInfoAsync(string schemaName, string tableName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询列信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="tableName"></param>
        /// <returns></returns>
        Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName, string tableName);

        /// <summary>查询指定表的列，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询列信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName);

        /// <summary>查询架构下的列，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ColumnInfoDto>> GetColumnListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询主键信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="tableName"></param>
        /// <returns></returns>
        Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName, string tableName);

        /// <summary>查询指定表的主键，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询主键信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName);

        /// <summary>查询架构下的主键，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<PrimaryModel>> GetPrimaryListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询外键信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="tableName"></param>
        /// <returns></returns>
        Task<List<ForeignModel>> GetForeignListAsync(string schemaName, string tableName);

        /// <summary>查询指定表的外键，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ForeignModel>> GetForeignListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询外键信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<ForeignModel>> GetForeignListAsync(string schemaName);

        /// <summary>查询架构下的外键，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ForeignModel>> GetForeignListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询索引信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="tableName"></param>
        /// <returns></returns>
        Task<List<IndexModel>> GetIndexListAsync(string schemaName, string tableName);

        /// <summary>查询指定表的索引，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<IndexModel>> GetIndexListAsync(string schemaName, string tableName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询索引信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<IndexModel>> GetIndexListAsync(string schemaName);

        /// <summary>查询架构下的索引，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<IndexModel>> GetIndexListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询视图列表
        /// </summary>
        /// <returns></returns>
        Task<List<ViewModel>> GetViewListAsync();

        /// <summary>列出视图，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ViewModel>> GetViewListAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询视图信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<ViewModel>> GetSchemaViewListAsync(string schemaName);

        /// <summary>查询架构下的视图，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ViewModel>> GetSchemaViewListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询单个视图信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="viewName"></param>
        /// <returns></returns>
        Task<ViewModel?> GetSchemaViewAsync(string schemaName, string viewName);

        /// <summary>查询指定视图，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<ViewModel?> GetSchemaViewAsync(string schemaName, string viewName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 获取数据库下存储过程
        /// </summary>
        /// <returns></returns>
        Task<List<DbProcModel>> GetProcListAsync();

        /// <summary>列出存储过程，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<DbProcModel>> GetProcListAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询存储过程信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<ProcModel>> GetSchemaProcListAsync(string schemaName);

        /// <summary>查询架构下的存储过程，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<ProcModel>> GetSchemaProcListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询 schema 下所有例程信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <returns></returns>
        Task<List<RoutineModel>> GetSchemaRoutineListAsync(string schemaName);

        /// <summary>查询架构下的例程，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<List<RoutineModel>> GetSchemaRoutineListAsync(string schemaName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询单个例程信息
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="routineName"></param>
        /// <returns></returns>
        Task<RoutineModel?> GetSchemaRoutineAsync(string schemaName, string routineName);

        /// <summary>查询指定例程，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<RoutineModel?> GetSchemaRoutineAsync(string schemaName, string routineName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>
        /// 查询表时间戳
        /// </summary>
        /// <param name="schemaName"></param>
        /// <param name="tableName"></param>
        /// <returns></returns>
        Task<TableTimestampDto?> GetTableTimestampAsync(string schemaName, string tableName);

        /// <summary>查询表时间戳，支持取消。未实现取消的第三方桥接抛出 NotSupportedException。</summary>
        Task<TableTimestampDto?> GetTableTimestampAsync(string schemaName, string tableName, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前桥接未提供可取消的元数据查询。");

        /// <summary>查询 PostgreSQL 指定架构下同名例程的全部重载。聚合仅返回签名，其余包含定义。未实现时抛出 NotSupportedException。</summary>
        Task<List<RoutineModel>> GetSchemaRoutineOverloadsAsync(string schemaName, string routineName, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前桥接未提供例程重载详情。");

        /// <summary>返回方言能力说明，不访问数据库，未知能力为空。</summary>
        DatabaseCapabilities GetCapabilities() => new(null, null, null, null, "当前桥接未声明能力。");

        /// <summary>获取指定架构和表的展示用建表语句。表不存在或不可见时返回空，未支持的数据库抛出 NotSupportedException。</summary>
        Task<TableDdlDto?> GetTableDdlAsync(string schemaName, string tableName, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前桥接未提供表定义。");

        /// <summary>获取目录中的表行数估算，不扫描用户表。表不存在或不可见时返回空，未支持的数据库抛出 NotSupportedException。</summary>
        Task<TableRowEstimateDto?> GetTableRowEstimateAsync(string schemaName, string tableName, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前桥接未提供行数估算。");
    }
}
