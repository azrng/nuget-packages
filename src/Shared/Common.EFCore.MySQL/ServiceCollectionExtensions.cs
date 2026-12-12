using Azrng.Core.Model;
using Azrng.EFCore;
using Azrng.Core.Helpers;
using Azrng.EFCore.MySQL;
using Azrng.EFCore.MySQL.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using System;

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>
    /// MySQL数据库
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services"></param>
        /// <param name="action"></param>
        /// <param name="builder"></param>
        /// <param name="dbContextOptionBuild"></param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFramework(this IServiceCollection services,
                                                            Action<EfCoreConnectOption> action,
                                                            Action<MySqlDbContextOptionsBuilder> builder = null,
                                                            Action<IServiceProvider, DbContextOptionsBuilder> dbContextOptionBuild =
                                                                null)
        {
            services.AddEntityFramework<BaseDbContext>(action, builder, dbContextOptionBuild);
            return services;
        }

        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services">自定义DbContext</param>
        /// <param name="action"></param>
        /// <param name="builder">例如设置迁移程序集：var migrationsAssembly = typeof(T).GetTypeInfo().Assembly.GetName().Name;</param>
        /// <param name="dbContextOptionBuild"></param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFramework<T>(this IServiceCollection services,
                                                               Action<EfCoreConnectOption> action,
                                                               Action<MySqlDbContextOptionsBuilder> builder = null,
                                                               Action<IServiceProvider, DbContextOptionsBuilder> dbContextOptionBuild =
                                                                   null)
            where T : DbContext
        {
            var config = new EfCoreConnectOption();
            action.Invoke(config);

            config.ParamVerify();

            // AutoDetect 会连接数据库探测版本，放在 lambda 外只执行一次，
            // 避免每次创建 DbContext 都产生一次额外连接往返
            var serverVersion = ServerVersion.AutoDetect(config.ConnectionString);

            services.AddDbContext<T>((provider, options) =>
            {
                options.UseMySql(config.ConnectionString, serverVersion, builder);

#if NET6_0
                options.UseBatchEF_MySQLPomelo();
#endif
                ModelOptions.Configure(options, DatabaseType.MySql, config.UseOldUpdateColumn, config.Schema, typeof(MySQLRepository<>));

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory != null)
                    options.UseLoggerFactory(loggerFactory);

                dbContextOptionBuild?.Invoke(provider, options);
            });

            Snowflake.ConfigureWorkerId(config.WorkId);

            // 转发到 AddDbContext<T>() 注册的同一实例，确保 DbContext 和 T 在同一 Scope 内是同一个对象
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(MySQLRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(MySQLRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.MySql;
            services.AddUnitOfWork<T>();

            return services;
        }

        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services">自定义DbContext</param>
        /// <param name="action"></param>
        /// <param name="builder">例如设置迁移程序集：var migrationsAssembly = typeof(T).GetTypeInfo().Assembly.GetName().Name;</param>
        /// <param name="dbContextOptionBuild"></param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFrameworkFactory<T>(this IServiceCollection services,
                                                                      Action<EfCoreConnectOption> action,
                                                                      Action<MySqlDbContextOptionsBuilder> builder = null,
                                                                      Action<IServiceProvider, DbContextOptionsBuilder>
                                                                          dbContextOptionBuild =
                                                                          null)
            where T : DbContext
        {
            var config = new EfCoreConnectOption();
            action.Invoke(config);

            config.ParamVerify();

            // AutoDetect 会连接数据库探测版本，放在 lambda 外只执行一次，
            // 避免每次创建 DbContext 都产生一次额外连接往返
            var serverVersion = ServerVersion.AutoDetect(config.ConnectionString);

            services.AddDbContextFactory<T>((provider, options) =>
            {
                options.UseMySql(config.ConnectionString, serverVersion, builder);

#if NET6_0
                options.UseBatchEF_MySQLPomelo();
#endif
                ModelOptions.Configure(options, DatabaseType.MySql, config.UseOldUpdateColumn, config.Schema, typeof(MySQLRepository<>));

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory != null)
                    options.UseLoggerFactory(loggerFactory);

                dbContextOptionBuild?.Invoke(provider, options);
            });

            Snowflake.ConfigureWorkerId(config.WorkId);

            // 转发到 AddDbContextFactory<T>() 注册的同一实例
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(MySQLRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(MySQLRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.MySql;
            services.AddUnitOfWork<T>();

            return services;
        }
    }
}
