using Azrng.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System;
using System.Linq;

namespace Azrng.EFCore
{
    /// <summary>
    /// 本组件参考自：yrjw.ORM.Chimp  非常感谢
    /// 本dll仅做个人学习使用
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// 注入服务添加ID生成类
        /// </summary>
        /// <param name="services"></param>
        /// <param name="workId"></param>
        /// <returns></returns>
        public static IServiceCollection AddIdHelper(this IServiceCollection services, int workId = 1)
        {
            Snowflake.ConfigureWorkerId(workId);
            return services;
        }

        /// <summary>
        /// 添加工作单元
        /// </summary>
        /// <param name="services"></param>
        /// <typeparam name="TContext"></typeparam>
        /// <remarks>该方法注入的上下文是TContext</remarks>
        /// <returns></returns>
        public static IServiceCollection AddUnitOfWork<TContext>(this IServiceCollection services)
            where TContext : DbContext
        {
            services.AddLogging();
            services.TryAddScoped<IUnitOfWork<TContext>, UnitOfWork<TContext>>();
            Func<IServiceProvider, IUnitOfWork> resolve = Resolve<TContext>;
            if (services.LastOrDefault(x => x.ServiceType == typeof(IUnitOfWork))?.ImplementationFactory == resolve)
                return services;

            // 转发注册，确保 IUnitOfWork 与 IUnitOfWork<TContext> 在同一 Scope 内解析到同一实例
            services.AddScoped<IUnitOfWork>(resolve);
            return services;
        }

        private static IUnitOfWork Resolve<TContext>(IServiceProvider provider) where TContext : DbContext
            => provider.GetRequiredService<IUnitOfWork<TContext>>();

        /// <summary>
        /// 为服务端 Blazor 注册按操作创建工作单元的工厂。请先注册对应的 DbContext 工厂。
        /// </summary>
        /// <typeparam name="TContext">每次操作独立创建的上下文类型。</typeparam>
        /// <param name="services">宿主的服务集合。</param>
        /// <exception cref="InvalidOperationException">尚未注册对应的 IDbContextFactory。</exception>
        public static IServiceCollection AddBlazorUnitOfWork<TContext>(this IServiceCollection services)
            where TContext : DbContext
        {
            if (!services.Any(x => x.ServiceType == typeof(IDbContextFactory<TContext>)))
                throw new InvalidOperationException($"请先调用 AddEntityFrameworkFactory<{typeof(TContext).Name}> 或 AddDbContextFactory 注册上下文工厂。");

            services.AddLogging();
            services.TryAddScoped<IUnitOfWorkFactory<TContext>, UnitOfWorkFactory<TContext>>();
            return services;
        }
    }
}
