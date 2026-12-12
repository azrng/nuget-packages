using Azrng.Core.Model;
using Azrng.EFCore;
using Azrng.Core.Helpers;
using Azrng.EFCore.InMemory;
using Azrng.EFCore.InMemory.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System;

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>
    /// 内存数据库
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services"></param>
        /// <param name="builder"></param>
        /// <param name="dataBaseName">数据库名字</param>
        /// <param name="workId">节点Id</param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFramework(this IServiceCollection services, string dataBaseName = "db", int workId = 1,
                                                            Action<InMemoryDbContextOptionsBuilder> builder = null)
        {
            services.AddEntityFramework<BaseDbContext>(dataBaseName, workId, builder);
            return services;
        }

        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services">自定义DbContext</param>
        /// <param name="builder"></param>
        /// <param name="dataBaseName">数据库名字</param>
        /// <param name="workId">节点ID</param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFramework<T>(this IServiceCollection services, string dataBaseName = "db", int workId = 1,
                                                               Action<InMemoryDbContextOptionsBuilder> builder = null) where T : DbContext
        {
            services.AddDbContext<T>(options =>
            {
                options.UseInMemoryDatabase(dataBaseName, builder);
                ModelOptions.Configure(options, DatabaseType.InMemory, false, null, typeof(InMemoryRepository<>));
            });

            Snowflake.ConfigureWorkerId(workId);

            // 转发到 AddDbContext<T>() 注册的同一实例，确保 DbContext 和 T 在同一 Scope 内是同一个对象
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(InMemoryRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(InMemoryRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.InMemory;
            services.AddUnitOfWork<T>();

            return services;
        }

        /// <summary>
        /// 注入服务
        /// </summary>
        /// <param name="services">自定义DbContext</param>
        /// <param name="builder"></param>
        /// <param name="dataBaseName">数据库名字</param>
        /// <param name="workId">节点ID</param>
        /// <returns></returns>
        public static IServiceCollection AddEntityFrameworkFactory<T>(this IServiceCollection services, string dataBaseName = "db",
                                                                      int workId = 1,
                                                                      Action<InMemoryDbContextOptionsBuilder> builder = null)
            where T : DbContext
        {
            services.AddDbContextFactory<T>(options =>
            {
                options.UseInMemoryDatabase(dataBaseName, builder);
                ModelOptions.Configure(options, DatabaseType.InMemory, false, null, typeof(InMemoryRepository<>));
            });

            Snowflake.ConfigureWorkerId(workId);

            // 转发到 AddDbContextFactory<T>() 注册的同一实例
            services.AddScoped<DbContext>(sp => sp.GetRequiredService<T>());
            services.AddScoped(typeof(IBaseRepository<>), typeof(InMemoryRepository<>));
            services.AddScoped(typeof(IBaseRepository<,>), typeof(InMemoryRepository<,>));
            EfCoreGlobalConfig.DbType = DatabaseType.InMemory;
            services.AddUnitOfWork<T>();

            return services;
        }
    }
}
