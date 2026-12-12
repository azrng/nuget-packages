using Azrng.DistributeLock.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Azrng.DistributeLock.PostgreSql
{
    /// <summary>
    /// 分布式锁扩展
    /// </summary>
    public static class LockProviderExtension
    {
        /// <summary>
        ///添加数据库分布式锁服务
        /// </summary>
        /// <param name="services"></param>
        /// <param name="connectionString">数据库连接字符串</param>
        /// <param name="schema">分布式锁表空间</param>
        /// <param name="table">分布式锁表名称</param>
        /// <returns></returns>
        public static IServiceCollection AddDbLockProvider(this IServiceCollection services, string connectionString,
            string schema = "public",
            string table = "distribute_lock")
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("数据库连接字符串不能为空", nameof(connectionString));
            if (string.IsNullOrWhiteSpace(schema))
                throw new ArgumentException("schema 不能为空", nameof(schema));
            if (string.IsNullOrWhiteSpace(table))
                throw new ArgumentException("table 不能为空", nameof(table));

            // 已注册的锁提供者及其配置保持一致，避免重复注册只覆盖部分依赖。
            if (services.Any(d => d.ServiceType == typeof(ILockProvider)))
                return services;

            services.AddSingleton<ILockProvider, DbLockProvider>();
            services.AddOptions().Configure<DbLockOptions>(x =>
            {
                x.ConnectionString = connectionString;
                x.Schema = schema;
                x.Table = table;
            });
            return services;
        }
    }
}