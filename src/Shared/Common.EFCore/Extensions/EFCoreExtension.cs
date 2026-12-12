using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading.Tasks;

namespace Azrng.EFCore.Extensions
{
    /// <summary>
    /// EF扩展类执行任何SQL
    /// </summary>
    public static class EfCoreExtension
    {
        /// <summary>
        /// 返回受影响行数
        /// </summary>
        /// <param name="facade">db.Database</param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static int ExecuteSqlCommand(this DatabaseFacade facade, string sql, params object[] parameters)
        {
            return WithCommand(facade, sql, parameters, command => command.ExecuteNonQuery());
        }

        /// <summary>
        /// 返回受影响行数
        /// </summary>
        /// <param name="facade">db.Database</param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static async Task<int> ExecuteSqlCommandAsync(this DatabaseFacade facade, string sql, params object[] parameters)
        {
            return await WithCommandAsync(facade, sql, parameters, command => command.ExecuteNonQueryAsync()).ConfigureAwait(false);
        }

        /// <summary>
        /// 返回首行首列
        /// </summary>
        /// <param name="facade">db.Database</param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static object ExecuteScalar(this DatabaseFacade facade, string sql, params object[] parameters)
        {
            return WithCommand(facade, sql, parameters, command => command.ExecuteScalar());
        }

        /// <summary>
        /// 返回首行首列
        /// </summary>
        /// <param name="facade">db.Database</param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static async Task<object> ExecuteScalarAsync(this DatabaseFacade facade, string sql, params object[] parameters)
        {
            return await WithCommandAsync(facade, sql, parameters, command => command.ExecuteScalarAsync()).ConfigureAwait(false);
        }

        /// <summary>
        /// 查询并返回DataTable
        /// </summary>
        /// <param name="facade">db.Database</param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static DataTable SqlQueryDataTable(this DatabaseFacade facade, string sql, params object[] parameters)
        {
            return WithCommand(facade, sql, parameters, command =>
            {
                using var reader = command.ExecuteReader();
                var table = new DataTable();
                table.Load(reader);
                return table;
            });
        }

        /// <summary>
        /// 查询并返回DataTable
        /// </summary>
        /// <param name="facade">db.Database</param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static async Task<DataTable> SqlQueryDataTableAsync(this DatabaseFacade facade, string sql, params object[] parameters)
        {
            return await WithCommandAsync(facade, sql, parameters, async command =>
            {
                await using var reader = await command.ExecuteReaderAsync().ConfigureAwait(false);
                var table = new DataTable();
                table.Load(reader);
                return table;
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// 查询并返回List
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="facade"></param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static List<T> SqlQueryList<T>(this DatabaseFacade facade, string sql, params object[] parameters)
            where T : class, new()
        {
            var dt = facade.SqlQueryDataTable(sql, parameters);
            return dt.ToList<T>();
        }

        /// <summary>
        /// 查询并返回List
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="facade"></param>
        /// <param name="sql">sql语句</param>
        /// <param name="parameters">参数，必须为 DbParameter 类型</param>
        /// <returns></returns>
        public static async Task<List<T>> SqlQueryListAsync<T>(this DatabaseFacade facade, string sql, params object[] parameters)
            where T : class, new()
        {
            var dt = await facade.SqlQueryDataTableAsync(sql, parameters).ConfigureAwait(false);
            return dt.ToList<T>();
        }

        #region 私有方法

        /// <summary>
        /// DataTable类型转为List类型
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="dt"></param>
        /// <returns></returns>
        private static List<T> ToList<T>(this DataTable dt) where T : class, new()
        {
            var propertyInfos = typeof(T).GetProperties();
            var list = new List<T>();
            foreach (DataRow row in dt.Rows)
            {
                var t = new T();
                foreach (var p in propertyInfos)
                {
                    if (dt.Columns.IndexOf(p.Name) != -1 && row[p.Name] != DBNull.Value)
                        p.SetValue(t, row[p.Name], null);
                }

                list.Add(t);
            }

            return list;
        }

        private static T WithCommand<T>(DatabaseFacade facade, string sql, object[] parameters, Func<DbCommand, T> execute)
        {
            var connection = facade.GetDbConnection();
            using var command = connection.CreateCommand();
            ConfigureCommand(facade, command, sql, parameters);
            var openedHere = connection.State != ConnectionState.Open;
            try
            {
                if (openedHere) connection.Open();
                return execute(command);
            }
            finally
            {
                if (openedHere) connection.Close();
            }
        }

        private static async Task<T> WithCommandAsync<T>(DatabaseFacade facade, string sql, object[] parameters,
                                                         Func<DbCommand, Task<T>> execute)
        {
            var connection = facade.GetDbConnection();
            await using var command = connection.CreateCommand();
            ConfigureCommand(facade, command, sql, parameters);
            var openedHere = connection.State != ConnectionState.Open;
            try
            {
                if (openedHere) await connection.OpenAsync().ConfigureAwait(false);
                return await execute(command).ConfigureAwait(false);
            }
            finally
            {
                if (openedHere) await connection.CloseAsync().ConfigureAwait(false);
            }
        }

        private static void ConfigureCommand(DatabaseFacade facade, DbCommand command, string sql, object[] parameters)
        {
            // 先校验并绑定参数，再打开连接。事务中必须同时复用连接和当前事务。
            ArgumentNullException.ThrowIfNull(parameters);
            command.CommandText = sql;
            if (facade.CurrentTransaction != null)
                command.Transaction = facade.CurrentTransaction.GetDbTransaction();

            foreach (var parameter in parameters)
            {
                if (parameter is not DbParameter dbParameter)
                    throw new ArgumentException(
                        $"SQL 参数必须是 DbParameter 类型，实际传入 {parameter?.GetType().Name ?? "null"}，请使用参数化查询", nameof(parameters));
                command.Parameters.Add(dbParameter);
            }
        }

        #endregion 私有方法
    }
}
