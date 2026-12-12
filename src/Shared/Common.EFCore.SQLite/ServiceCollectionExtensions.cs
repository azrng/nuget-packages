using Azrng.Core.Model;
using Azrng.EFCore;
using Azrng.Core.Helpers;
using Azrng.EFCore.SQLite;
using Azrng.EFCore.SQLite.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using System;

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>
    /// SQLite数据库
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
                                                            Action<SqliteDbContextOptionsBuilder> builder = null,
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
        /// <param name="builder"></param>
        /// <param name="dbContextOptionBuild"></param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFramework<T>(this IServiceCollection services,
                                                               Action<EfCoreConnectOption> action,
                                                               Action<SqliteDbContextOptionsBuilder> builder = null,
                                                               Action<IServiceProvider, DbContextOptionsBuilder> dbContextOptionBuild =
                                                                   null)
            where T : DbContext
        {
            var config = new EfCoreConnectOption();
            action.Invoke(config);

            config.ParamVerify();

            services.AddDbContext<T>((provider, options) =>
            {
                options.UseSqlite(config.ConnectionString, builder);

#if NET6_0
                options.UseBatchEF_Sqlite();
#endif
                ModelOptions.Configure(options, DatabaseType.Sqlite, config.UseOldUpdateColumn, config.Schema, typeof(SqliteRepository<>));

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory != null)
                    options.UseLoggerFactory(loggerFactory);

                dbContextOptionBuild?.Invoke(provider, options);
            });

            Snowflake.ConfigureWorkerId(config.WorkId);

            // 转发到 AddDbContext<T>() 注册的同一实例，确保 DbContext 和 T 在同一 Scope 内是同一个对象
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(SqliteRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(SqliteRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.Sqlite;
            services.AddUnitOfWork<T>();

            return services;
        }

        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services">自定义DbContext</param>
        /// <param name="action"></param>
        /// <param name="builder"></param>
        /// <param name="dbContextOptionBuild"></param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFrameworkFactory<T>(this IServiceCollection services,
                                                                      Action<EfCoreConnectOption> action,
                                                                      Action<SqliteDbContextOptionsBuilder> builder = null,
                                                                      Action<IServiceProvider, DbContextOptionsBuilder>
                                                                          dbContextOptionBuild =
                                                                          null)
            where T : DbContext
        {
            var config = new EfCoreConnectOption();
            action.Invoke(config);

            config.ParamVerify();

            services.AddDbContextFactory<T>((provider, options) =>
            {
                options.UseSqlite(config.ConnectionString, builder);

#if NET6_0
                options.UseBatchEF_Sqlite();
#endif
                ModelOptions.Configure(options, DatabaseType.Sqlite, config.UseOldUpdateColumn, config.Schema, typeof(SqliteRepository<>));

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory != null)
                    options.UseLoggerFactory(loggerFactory);

                dbContextOptionBuild?.Invoke(provider, options);
            });

            Snowflake.ConfigureWorkerId(config.WorkId);

            // 转发到 AddDbContextFactory<T>() 注册的同一实例
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(SqliteRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(SqliteRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.Sqlite;
            services.AddUnitOfWork<T>();

            return services;
        }
    }
}
