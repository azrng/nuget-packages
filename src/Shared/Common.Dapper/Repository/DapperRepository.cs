using Dapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.Dapper.Repository
{
    /// <summary>
    /// dapper仓储的基类
    /// </summary>
    public class DapperRepository : IDapperRepository
    {
        /// <summary>
        /// 数据库链接
        /// </summary>
        private readonly IDbConnection _dbConnection;

        /// <summary>
        /// 日志记录器
        /// </summary>
        private readonly ILogger<DapperRepository>? _logger;

        private readonly DapperRepositoryOptions _options;

        public DapperRepository(IDbConnection dbConnection,
                                ILogger<DapperRepository>? logger = null,
                                DapperRepositoryOptions? options = null)
        {
            _dbConnection = dbConnection;
            _logger = logger;
            _options = options ?? new DapperRepositoryOptions();
        }

        public List<T>? Query<T>(string sql,
                                 object? param = null,
                                 IDbTransaction? transaction = null,
                                 int? commandTimeout = null,
                                 CommandType? commandType = null)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType);
            return ExecuteWithLogging(
                () => _dbConnection.Query<T>(command)?.ToList(),
                result => result?.Count ?? 0);
        }

        public async Task<List<T>?> QueryAsync<T>(string sql,
                                                   object? param = null,
                                                   IDbTransaction? transaction = null,
                                                   int? commandTimeout = null,
                                                   CommandType? commandType = null,
                                                   CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(
                async () => (await _dbConnection.QueryAsync<T>(command))?.ToList(),
                result => result?.Count ?? 0);
        }

        public T? QueryFirstOrDefault<T>(string sql,
                                         object? param = null,
                                         IDbTransaction? transaction = null,
                                         int? commandTimeout = null,
                                         CommandType? commandType = null)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType);
            return ExecuteWithLogging(
                () => _dbConnection.QueryFirstOrDefault<T>(command),
                result => result != null ? 1 : 0);
        }

        public async Task<T?> QueryFirstOrDefaultAsync<T>(string sql,
                                                           object? param = null,
                                                           IDbTransaction? transaction = null,
                                                           int? commandTimeout = null,
                                                           CommandType? commandType = null,
                                                           CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(
                async () => await _dbConnection.QueryFirstOrDefaultAsync<T>(command),
                result => result != null ? 1 : 0);
        }

        public async Task<Tuple<IEnumerable<T1>, IEnumerable<T2>>> QueryMultipleAsync<T1, T2>(string sql,
                                                                                                object? param = null,
                                                                                                IDbTransaction? transaction = null,
                                                                                                int? commandTimeout = null,
                                                                                                CommandType? commandType = null,
                                                                                                CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(async () =>
            {
                using var result = await _dbConnection.QueryMultipleAsync(command);
                var set1 = (await result.ReadAsync<T1>()).ToList();
                var set2 = (await result.ReadAsync<T2>()).ToList();
                return new Tuple<IEnumerable<T1>, IEnumerable<T2>>(set1, set2);
            }, result => result.Item1.Count() + result.Item2.Count());
        }

        public async Task<Tuple<IEnumerable<T1>, IEnumerable<T2>, IEnumerable<T3>>> QueryMultipleAsync<T1, T2, T3>(
            string sql,
            object? param = null,
            IDbTransaction? transaction = null,
            int? commandTimeout = null,
            CommandType? commandType = null,
            CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(async () =>
            {
                using var result = await _dbConnection.QueryMultipleAsync(command);
                var set1 = (await result.ReadAsync<T1>()).ToList();
                var set2 = (await result.ReadAsync<T2>()).ToList();
                var set3 = (await result.ReadAsync<T3>()).ToList();
                return new Tuple<IEnumerable<T1>, IEnumerable<T2>, IEnumerable<T3>>(set1, set2, set3);
            }, result => result.Item1.Count() + result.Item2.Count() + result.Item3.Count());
        }

        public async Task<IEnumerable<T>> QueryMultipleSameResultSetAsync<T>(string sql,
                                                                              object? param = null,
                                                                              IDbTransaction? transaction = null,
                                                                              int? commandTimeout = null,
                                                                              CommandType? commandType = null,
                                                                              CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(async () =>
            {
                var resultList = new List<T>();
                using var multi = await _dbConnection.QueryMultipleAsync(command);

                while (!multi.IsConsumed)
                {
                    var result = (await multi.ReadAsync<T>()).ToList();
                    if (result.Count > 0)
                    {
                        resultList.AddRange(result);
                    }
                }

                return (IEnumerable<T>)resultList;
            }, result => result.Count());
        }

        public int Execute(string sql,
                           object? param = null,
                           IDbTransaction? transaction = null,
                           int? commandTimeout = null,
                           CommandType? commandType = null)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType);
            return ExecuteWithLogging(
                () => _dbConnection.Execute(command),
                result => result);
        }

        public async Task<int> ExecuteAsync(string sql,
                                            object? param = null,
                                            IDbTransaction? transaction = null,
                                            int? commandTimeout = null,
                                            CommandType? commandType = null,
                                            CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(
                async () => await _dbConnection.ExecuteAsync(command),
                result => result);
        }

        public int ExecuteBatch(string sql,
                                IEnumerable<object> param,
                                IDbTransaction? transaction = null,
                                int? commandTimeout = null,
                                CommandType? commandType = null)
        {
            ArgumentNullException.ThrowIfNull(param);
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType);
            return ExecuteWithLogging(
                () => _dbConnection.Execute(command),
                result => result);
        }

        public async Task<int> ExecuteBatchAsync(string sql,
                                                 IEnumerable<object> param,
                                                 IDbTransaction? transaction = null,
                                                 int? commandTimeout = null,
                                                 CommandType? commandType = null,
                                                 CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(param);
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(
                async () => await _dbConnection.ExecuteAsync(command),
                result => result);
        }

        public T ExecuteScalar<T>(string sql,
                                  object? param = null,
                                  IDbTransaction? transaction = null,
                                  int? commandTimeout = null,
                                  CommandType? commandType = null)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType);
            return ExecuteWithLogging(
                () => _dbConnection.ExecuteScalar<T>(command),
                result => result != null ? 1 : 0);
        }

        public async Task<T> ExecuteScalarAsync<T>(string sql,
                                                   object? param = null,
                                                   IDbTransaction? transaction = null,
                                                   int? commandTimeout = null,
                                                   CommandType? commandType = null,
                                                   CancellationToken cancellationToken = default)
        {
            var command = CreateCommandDefinition(sql, param, transaction, commandTimeout, commandType, cancellationToken);
            return await ExecuteWithLoggingAsync(
                async () => await _dbConnection.ExecuteScalarAsync<T>(command),
                result => result != null ? 1 : 0);
        }

        public async Task<PagedResult<T>> QueryPagedAsync<T>(string dataSql,
                                                              string countSql,
                                                              object? param = null,
                                                              IDbTransaction? transaction = null,
                                                              int? commandTimeout = null,
                                                              CommandType? commandType = null,
                                                              CancellationToken cancellationToken = default)
        {
            return await ExecuteWithLoggingAsync(async () =>
            {
                var dataCommand = CreateCommandDefinition(dataSql,
                    param,
                    transaction,
                    commandTimeout,
                    commandType,
                    cancellationToken);
                var countCommand = CreateCommandDefinition(countSql,
                    param,
                    transaction,
                    commandTimeout,
                    commandType,
                    cancellationToken);

                var items = (await _dbConnection.QueryAsync<T>(dataCommand)).ToList();
                var totalCount = await _dbConnection.ExecuteScalarAsync<long>(countCommand);

                return new PagedResult<T>
                {
                    Items = items,
                    TotalCount = totalCount
                };
            }, result => result.Items.Count);
        }

        public void ExecuteInTransaction(Action<IDbTransaction> action,
                                         IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            ArgumentNullException.ThrowIfNull(action);
            RejectAsyncCallback(action, typeof(void));
            ExecuteInTransaction(transaction =>
            {
                action(transaction);
                return 0;
            }, isolationLevel);
        }

        public TResult ExecuteInTransaction<TResult>(Func<IDbTransaction, TResult> action,
                                                     IsolationLevel isolationLevel = IsolationLevel.ReadCommitted)
        {
            ArgumentNullException.ThrowIfNull(action);
            RejectAsyncCallback(action, typeof(TResult));
            return ExecuteWithLogging(() =>
            {
                var openedHere = _dbConnection.State != ConnectionState.Open;
                if (openedHere)
                {
                    _dbConnection.Open();
                }

                IDbTransaction? transaction = null;
                var committed = false;
                try
                {
                    transaction = _dbConnection.BeginTransaction(isolationLevel);
                    var result = action(transaction);
                    if (result is Task || result != null && IsValueTask(result.GetType()))
                        throw new ArgumentException("异步回调请使用 ExecuteInTransactionAsync", nameof(action));

                    transaction.Commit();
                    committed = true;
                    return result;
                }
                catch
                {
                    if (transaction != null) TryRollback(transaction);
                    throw;
                }
                finally
                {
                    try
                    {
                        transaction?.Dispose();
                    }
                    catch (Exception ex) when (!committed)
                    {
                        LogCleanupFailure(ex);
                    }
                    finally
                    {
                        if (openedHere)
                        {
                            try { _dbConnection.Close(); }
                            catch (Exception ex) when (!committed) { LogCleanupFailure(ex); }
                        }
                    }
                }
            }, result => result != null ? 1 : 0);
        }

        public async Task ExecuteInTransactionAsync(Func<IDbTransaction, Task> action,
                                                    IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
                                                    CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);
            await ExecuteInTransactionAsync(async transaction =>
            {
                await action(transaction);
                return 0;
            }, isolationLevel, cancellationToken);
        }

        public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<IDbTransaction, Task<TResult>> action,
                                                                      IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
                                                                      CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(action);
            return await ExecuteWithLoggingAsync(async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var openedHere = _dbConnection.State != ConnectionState.Open;
                if (openedHere)
                    await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

                IDbTransaction? transaction = null;
                var committed = false;
                try
                {
                    // 仅实现 IDbConnection 的驱动没有可接受取消令牌的异步接口。
                    cancellationToken.ThrowIfCancellationRequested();
                    transaction = await BeginTransactionAsync(isolationLevel, cancellationToken).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = await action(transaction).ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    await CommitTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
                    committed = true;
                    return result;
                }
                catch
                {
                    if (transaction != null) await TryRollbackAsync(transaction).ConfigureAwait(false);
                    throw;
                }
                finally
                {
                    try
                    {
                        if (transaction is IAsyncDisposable disposable)
                            await disposable.DisposeAsync().ConfigureAwait(false);
                        else
                            transaction?.Dispose();
                    }
                    catch (Exception ex) when (!committed)
                    {
                        LogCleanupFailure(ex);
                    }
                    finally
                    {
                        if (openedHere)
                        {
                            try { await CloseConnectionAsync().ConfigureAwait(false); }
                            catch (Exception ex) when (!committed) { LogCleanupFailure(ex); }
                        }
                    }
                }
            }, result => result != null ? 1 : 0);
        }

        private static bool IsValueTask(Type type) =>
            type == typeof(ValueTask) || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>);

        private static void RejectAsyncCallback(Delegate action, Type resultType)
        {
            // 同步泛型重载可以推断出 TResult = Task，也可能收到 async void 委托。
            if (typeof(Task).IsAssignableFrom(resultType) || IsValueTask(resultType) ||
                action.Method.IsDefined(typeof(AsyncStateMachineAttribute), false))
                throw new ArgumentException("异步回调请使用 ExecuteInTransactionAsync", nameof(action));
        }

        private void LogCleanupFailure(Exception error)
        {
            _logger?.LogError("事务清理失败，保留原异常，清理异常类型：{ErrorType}", error.GetType().Name);
        }

        private void LogRollbackFailure(Exception error)
        {
            _logger?.LogError("事务回滚失败，异常类型：{ErrorType}", error.GetType().Name);
        }

        private TResult ExecuteWithLogging<TResult>(Func<TResult> executeFunc,
                                                     Func<TResult, int>? getRowCount = null,
                                                     [CallerMemberName] string operation = "")
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = executeFunc();
                LogSuccess(operation, stopwatch, getRowCount?.Invoke(result) ?? 0);
                return result;
            }
            catch (Exception ex)
            {
                LogFailure(operation, stopwatch, ex);
                throw;
            }
        }

        private async Task<TResult> ExecuteWithLoggingAsync<TResult>(Func<Task<TResult>> executeFunc,
                                                                     Func<TResult, int>? getRowCount = null,
                                                                     [CallerMemberName] string operation = "")
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = await executeFunc();
                LogSuccess(operation, stopwatch, getRowCount?.Invoke(result) ?? 0);
                return result;
            }
            catch (Exception ex)
            {
                LogFailure(operation, stopwatch, ex);
                throw;
            }
        }

        private void LogSuccess(string operation, Stopwatch stopwatch, int rowCount)
        {
            _logger?.LogInformation("数据库操作 {Operation} 完成，耗时 {ElapsedMs}ms，行数 {RowCount}",
                operation, stopwatch.ElapsedMilliseconds, rowCount);
        }

        private void LogFailure(string operation, Stopwatch stopwatch, Exception error)
        {
            // SQL 字面量和驱动异常消息均可能包含敏感数据。
            _logger?.LogError("数据库操作 {Operation} 失败，耗时 {ElapsedMs}ms，异常类型 {ErrorType}",
                operation, stopwatch.ElapsedMilliseconds, error.GetType().Name);
        }

        private CommandDefinition CreateCommandDefinition(string sql,
                                                          object? param = null,
                                                          IDbTransaction? transaction = null,
                                                          int? commandTimeout = null,
                                                          CommandType? commandType = null,
                                                          CancellationToken cancellationToken = default)
        {
            var timeout = commandTimeout ?? _options.DefaultCommandTimeout;
            return new CommandDefinition(sql,
                param,
                transaction,
                timeout,
                commandType,
                cancellationToken: cancellationToken);
        }

        private async Task OpenConnectionAsync(CancellationToken cancellationToken)
        {
            if (_dbConnection is DbConnection dbConnection)
            {
                await dbConnection.OpenAsync(cancellationToken);
                return;
            }

            _dbConnection.Open();
        }

        private async Task CloseConnectionAsync()
        {
            if (_dbConnection is DbConnection connection)
            {
                await connection.CloseAsync();
                return;
            }

            _dbConnection.Close();
        }

        private async Task<IDbTransaction> BeginTransactionAsync(IsolationLevel isolationLevel,
                                                                 CancellationToken cancellationToken)
        {
            if (_dbConnection is DbConnection dbConnection)
            {
                return await dbConnection.BeginTransactionAsync(isolationLevel, cancellationToken);
            }

            return _dbConnection.BeginTransaction(isolationLevel);
        }

        private static async Task CommitTransactionAsync(IDbTransaction transaction,
                                                         CancellationToken cancellationToken)
        {
            if (transaction is DbTransaction dbTransaction)
            {
                await dbTransaction.CommitAsync(cancellationToken);
                return;
            }

            transaction.Commit();
        }

        private void TryRollback(IDbTransaction transaction)
        {
            try
            {
                transaction.Rollback();
            }
            catch (Exception error)
            {
                LogRollbackFailure(error);
            }
        }

        private async Task TryRollbackAsync(IDbTransaction transaction)
        {
            if (transaction is not DbTransaction dbTransaction)
            {
                TryRollback(transaction);
                return;
            }

            try
            {
                // 即使请求已取消，也必须尝试回滚，且不能覆盖业务或提交异常。
                await dbTransaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception error)
            {
                LogRollbackFailure(error);
            }
        }
    }
}
