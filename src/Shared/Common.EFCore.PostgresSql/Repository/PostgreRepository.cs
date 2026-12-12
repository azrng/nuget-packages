using Azrng.EFCore.Entities;
using Microsoft.EntityFrameworkCore;
using System;
#if NET6_0
using System.Linq;
#endif
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Azrng.EFCore.PostgresSql.Repository
{
    /// <summary>
    /// 基础操作类
    /// </summary>
    /// <typeparam name="TEntity"></typeparam>
    public class PostgreRepository<TEntity> : BaseRepository<TEntity>, IBaseRepository<TEntity> where TEntity : IEntity
    {
        public PostgreRepository(DbContext dbContext) : base(dbContext)
        {
        }

        public override async Task<int> DeleteAsync(Expression<Func<TEntity, bool>> expression)
        {
#if NET6_0
            return MarkForRefresh(await _dbContext.DeleteRangeAsync(expression).ConfigureAwait(false));
#else
            return await base.DeleteAsync(expression).ConfigureAwait(false);
#endif
        }
    }
}
