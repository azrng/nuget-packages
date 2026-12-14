using System.Data.Common;

namespace Azrng.DataAccess
{
    /// <summary>限行查询结果，Rows 包含可选表头，WasTruncated 表示存在未返回的数据行。</summary>
    public sealed record ArrayQueryResult(object[][] Rows, bool WasTruncated);

    public interface IDbHelper
    {
        /// <summary>
        /// 连接字符串
        /// </summary>
        string ConnectionString { get; }

        /// <summary>
        /// 连接测试
        /// </summary>
        /// <returns></returns>
        Task<bool> ConnectionTestAsync();

        /// <summary>测试连接，连接失败返回 false，调用方取消时抛出取消异常。</summary>
        Task<bool> ConnectionTestAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>打开由调用方独占并释放的连接。同一事务内的命令须使用此连接和事务对象。</summary>
        Task<DbConnection> OpenSessionAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>最多保留 maxFetchRows 条数据，表头不计入上限。超时单位为秒。</summary>
        Task<ArrayQueryResult> QueryArrayLimitedAsync(string sql, int maxFetchRows, object? parameters = null,
            bool header = true, int? commandTimeout = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>查询首行，无行时抛出异常。命令超时单位为秒，空值沿用默认设置。</summary>
        Task<T?> QueryFirstAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>查询首行，无行时返回默认值。命令超时单位为秒，空值沿用默认设置。</summary>
        Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>查询首行首列。命令超时单位为秒，空值沿用默认设置。</summary>
        Task<T?> QueryScalarAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>查询总行数。命令超时单位为秒，空值沿用默认设置。</summary>
        Task<int> GetDataCountAsync(string sourceSql, object? param, int? commandTimeout, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现不支持此操作。");

        /// <summary>
        /// 查询第一条数据
        /// </summary>
        /// <param name="sql"></param>
        /// <param name="parameter"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        Task<T?> QueryFirstAsync<T>(string sql, object? parameter = null);

        /// <summary>
        /// 查询第一条数据
        /// </summary>
        /// <param name="sql"></param>
        /// <param name="parameter"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        Task<T?> QueryFirstOrDefaultAsync<T>(string sql, object? parameter = null);

        /// <summary>
        /// 执行sql返回二维数组
        /// </summary>
        /// <param name="sql">sql</param>
        /// <param name="parameters">参数</param>
        /// <param name="header">是否包含标题</param>
        /// <returns></returns>
        Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true);

        /// <summary>按指定命令超时（秒，空值沿用默认设置）执行，支持通过取消令牌中止操作。</summary>
        Task<object[][]> QueryArrayAsync(string sql, object? parameters, bool header, int? commandTimeout,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现未提供命令超时与取消支持。");

        /// <summary>
        /// 查询首行首列
        /// </summary>
        /// <param name="sql"></param>
        /// <param name="parameter"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        Task<T?> QueryScalarAsync<T>(string sql, object? parameter = null);

        /// <summary>
        /// 执行sql
        /// </summary>
        /// <param name="sql"></param>
        /// <param name="parameter">参数</param>
        /// <param name="commandTimeout">命令超时秒数</param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        Task<List<T>> QueryAsync<T>(string sql, object? parameter = null, int? commandTimeout = null);

        /// <summary>按指定命令超时（秒，空值沿用默认设置）执行，支持通过取消令牌中止操作。</summary>
        Task<List<T>> QueryAsync<T>(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前数据库实现未提供命令超时与取消支持。");

        /// <summary>
        /// 执行操作
        /// </summary>
        /// <param name="sql"></param>
        /// <param name="parameter"></param>
        /// <returns></returns>
        Task<int> ExecuteAsync(string sql, object? parameter = null);

        /// <summary>按指定命令超时（秒，空值沿用默认设置）执行，支持通过取消令牌中止操作。</summary>
        Task<int> ExecuteAsync(string sql, object? parameter, int? commandTimeout, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("当前数据库实现未提供命令超时与取消支持。");

        /// <summary>
        /// 根据sql获取总页数
        /// </summary>
        /// <param name="sourceSql">不带count统计的原始sql</param>
        /// <param name="param"></param>
        /// <returns></returns>
        Task<int> GetDataCountAsync(string sourceSql, object? param = null);

        /// <summary>
        /// 设置参数
        /// </summary>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <returns></returns>
        DbParameter SetParameter(string key, object value);

        /// <summary>
        /// 根据sql分页
        /// </summary>
        /// <param name="sourceSql"></param>
        /// <param name="pageIndex"></param>
        /// <param name="pageSize"></param>
        /// <param name="param"></param>
        /// <param name="orderColumn"></param>
        /// <param name="orderDirection"></param>
        /// <param name="commandTimeout">命令超时秒数</param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        Task<IEnumerable<T>> GetSplitPageDataAsync<T>(string sourceSql, int pageIndex, int pageSize,
                                                      object? param = null, string? orderColumn = null, string? orderDirection = null,
                                                      int? commandTimeout = null);

        /// <summary>按指定命令超时（秒，空值沿用默认设置）执行，支持通过取消令牌中止操作。</summary>
        Task<IEnumerable<T>> GetSplitPageDataAsync<T>(string sourceSql, int pageIndex, int pageSize,
            object? param, string? orderColumn, string? orderDirection, int? commandTimeout, CancellationToken cancellationToken)
            => throw new NotSupportedException("当前数据库实现未提供命令超时与取消支持。");

        /// <summary>
        /// 构建分页sql
        /// </summary>
        /// <param name="sourceSql"></param>
        /// <param name="pageIndex"></param>
        /// <param name="pageSize"></param>
        /// <param name="orderColumn"></param>
        /// <param name="orderDirection"></param>
        /// <returns></returns>
        string BuildSplitPageSql(string sourceSql, int pageIndex, int pageSize, string? orderColumn = null,
                                 string? orderDirection = null);
    }
}
