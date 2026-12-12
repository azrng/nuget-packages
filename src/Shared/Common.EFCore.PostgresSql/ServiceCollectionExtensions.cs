using Azrng.Core.Model;
using Azrng.EFCore;
using Azrng.Core.Helpers;
using Azrng.EFCore.PostgresSql;
using Azrng.EFCore.PostgresSql.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;
using System;

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>
    /// PostgreSQL数据库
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
                                                            Action<NpgsqlDbContextOptionsBuilder> builder = null,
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
        /// <remarks>该方法注入的上下文是DbContext</remarks>
        /// <returns></returns>
        public static IServiceCollection AddEntityFramework<T>(this IServiceCollection services,
                                                               Action<EfCoreConnectOption> action,
                                                               Action<NpgsqlDbContextOptionsBuilder> builder = null,
                                                               Action<IServiceProvider, DbContextOptionsBuilder> dbContextOptionBuild =
                                                                   null)
            where T : DbContext
        {
            var config = new EfCoreConnectOption();
            action.Invoke(config);

            config.ParamVerify();

            services.AddDbContext<T>((provider, options) =>
            {
                options.UseNpgsql(config.ConnectionString, builder);

#if NET6_0
                options.UseBatchEF_Npgsql();
#endif
                ModelOptions.Configure(options, DatabaseType.PostgresSql, config.UseOldUpdateColumn, config.Schema, typeof(PostgreRepository<>));

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory != null)
                    options.UseLoggerFactory(loggerFactory);

                if (config.IsSnakeCaseNaming)
                    options.UseSnakeCaseNamingConvention();

                dbContextOptionBuild?.Invoke(provider, options);
            });

            Snowflake.ConfigureWorkerId(config.WorkId);

            // 转发到 AddDbContext<T>() 注册的同一实例，确保 DbContext 和 T 在同一 Scope 内是同一个对象
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(PostgreRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(PostgreRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.PostgresSql;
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
        /// <remarks>该方法注入的上下文是DbContext</remarks>
        /// <returns></returns>
        public static IServiceCollection AddEntityFrameworkFactory<T>(this IServiceCollection services,
                                                                      Action<EfCoreConnectOption> action,
                                                                      Action<NpgsqlDbContextOptionsBuilder> builder = null,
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
                options.UseNpgsql(config.ConnectionString, builder);

#if NET6_0
                options.UseBatchEF_Npgsql();
#endif
                ModelOptions.Configure(options, DatabaseType.PostgresSql, config.UseOldUpdateColumn, config.Schema, typeof(PostgreRepository<>));

                var loggerFactory = provider.GetService<ILoggerFactory>();
                if (loggerFactory != null)
                    options.UseLoggerFactory(loggerFactory);

                if (config.IsSnakeCaseNaming)
                    options.UseSnakeCaseNamingConvention();

                dbContextOptionBuild?.Invoke(provider, options);
            });

            Snowflake.ConfigureWorkerId(config.WorkId);

            // 转发到 AddDbContextFactory<T>() 注册的同一实例
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(PostgreRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(PostgreRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.PostgresSql;
            services.AddUnitOfWork<T>();

            return services;
        }
    }
}
