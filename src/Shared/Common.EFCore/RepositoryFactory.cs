using Azrng.EFCore.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System;

namespace Azrng.EFCore
{
    /// <summary>
    /// 使用显式指定的上下文创建对应的仓储。
    /// </summary>
    public static class RepositoryFactory
    {
        /// <summary>
        /// 创建与当前上下文配置匹配的仓储。上下文由调用方管理。
        /// </summary>
        public static IBaseRepository<TEntity> GenerateRepository<TEntity>(DbContext dbContext)
            where TEntity : IEntity
        {
            var options = dbContext.GetService<IDbContextOptions>().FindExtension<ModelOptions>();
            if (options == null)
                return new BaseRepository<TEntity>(dbContext);

            // 使用当前上下文创建对应提供程序的仓储，不能从外层作用域解析另一个上下文。
            var type = options.RepositoryType.MakeGenericType(typeof(TEntity));
            return (IBaseRepository<TEntity>)Activator.CreateInstance(type, dbContext);
        }
    }
}