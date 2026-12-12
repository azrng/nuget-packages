using Azrng.Core.Extension;
using Azrng.Core.Requests;
using Azrng.Core.Results;
using Azrng.EFCore.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;

namespace Azrng.EFCore
{
    /// <summary>
    /// 基础操作类
    /// </summary>
    /// <typeparam name="TEntity"></typeparam>
    public class BaseRepository<TEntity> : IBaseRepository<TEntity> where TEntity : IEntity
    {
        protected readonly DbContext _dbContext;

        // 批量命令绕过跟踪器。只标记当时已跟踪的实例，按主键再次读取时再刷新，
        // 不清空整个上下文，也不丢弃用户正在编辑的字段。
        private static readonly ConditionalWeakTable<TEntity, object> RefreshOnRead = new();

        public BaseRepository(DbContext dbContext)
        {
            _dbContext = dbContext;
        }

        /// <summary>
        /// 追踪的实体
        /// </summary>
        public IQueryable<TEntity> Entities => _dbContext.Set<TEntity>();

        /// <summary>
        /// 不追踪的实体
        /// </summary>
        public IQueryable<TEntity> EntitiesNoTacking => _dbContext.Set<TEntity>().AsNoTracking();

        #region 查询类

        public virtual async Task<TEntity> GetByIdAsync(object id)
        {
            var entity = await _dbContext.Set<TEntity>().FindAsync(id).ConfigureAwait(false);
            if (entity == null || !RefreshOnRead.TryGetValue(entity, out _))
                return entity;

            var entry = _dbContext.Entry(entity);
            if (entry.State == EntityState.Unchanged)
            {
                await entry.ReloadAsync().ConfigureAwait(false);
                RefreshOnRead.Remove(entity);
            }

            return entry.State == EntityState.Detached ? null : entity;
        }

        public virtual async Task<TEntity> GetAsync(Expression<Func<TEntity, bool>> expression, bool isTracking = false)
        {
            return await GetQueryable(isTracking).Where(expression).FirstOrDefaultAsync().ConfigureAwait(false);
        }

        public virtual async Task<List<TEntity>> GetListAsync(Expression<Func<TEntity, bool>> expression,
                                                                     bool isTracking = false)
        {
            return await GetQueryable(isTracking).Where(expression).ToListAsync().ConfigureAwait(false);
        }

        public virtual async Task<GetQueryPageResult<T>> GetPageListAsync<T>(IQueryable<T> query, GetPageSortRequest vm)
            where T : IEntity
        {
            ArgumentNullException.ThrowIfNull(vm);
            var total = await query.LongCountAsync().ConfigureAwait(false);
            if (vm.SortContents is { Length: > 0 })
                query = query.OrderBy(vm.SortContents);
            var result = await query.PagedBy(vm).ToListAsync().ConfigureAwait(false);
            return new GetQueryPageResult<T>(result, new GetQueryPageResult(vm, total));
        }

        public virtual async Task<bool> AnyAsync(Expression<Func<TEntity, bool>> expression = null)
        {
            if (expression is null)
                return await EntitiesNoTacking.AnyAsync().ConfigureAwait(false);
            return await EntitiesNoTacking.AnyAsync(expression).ConfigureAwait(false);
        }

        public virtual async Task<int> CountAsync(Expression<Func<TEntity, bool>> expression = null)
        {
            if (expression is null)
                return await EntitiesNoTacking.CountAsync().ConfigureAwait(false);
            return await EntitiesNoTacking.CountAsync(expression).ConfigureAwait(false);
        }

        public virtual async Task<long> CountLongAsync(Expression<Func<TEntity, bool>> expression = null)
        {
            if (expression is null)
                return await EntitiesNoTacking.LongCountAsync().ConfigureAwait(false);
            return await EntitiesNoTacking.LongCountAsync(expression).ConfigureAwait(false);
        }

        #endregion

        #region 操作类

        public virtual async Task<int> AddAsync(TEntity entity, bool submit = false)
        {
            await _dbContext.Set<TEntity>().AddAsync(entity).ConfigureAwait(false);
            if (submit)
                return await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            return 1;
        }

        public virtual async Task<int> AddAsync(IEnumerable<TEntity> entities, bool submit = false)
        {
            await _dbContext.Set<TEntity>().AddRangeAsync(entities).ConfigureAwait(false);

            if (submit)
                return await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            return 1;
        }

        public virtual async Task<int> UpdateAsync(TEntity entity, bool submit = false)
        {
            _dbContext.Set<TEntity>().Update(entity);
            if (submit)
                return await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            return 1;
        }

#if NET7_0_OR_GREATER && (!NET10_0_OR_GREATER)
        public async Task<int> UpdateAsync(Expression<Func<TEntity, bool>> predict,
            Expression<Func<SetPropertyCalls<TEntity>, SetPropertyCalls<TEntity>>> setPropertyCalls)
        {
            var query = Entities.Where(predict);
            var affected = IsInMemory
                ? await MemoryBatch.UpdateAsync(_dbContext, query, setPropertyCalls).ConfigureAwait(false)
                : await query.ExecuteUpdateAsync(setPropertyCalls).ConfigureAwait(false);
            return MarkForRefresh(affected);
        }
#elif NET10_0_OR_GREATER
        public async Task<int> UpdateAsync(Expression<Func<TEntity, bool>> predict, Action<UpdateSettersBuilder<TEntity>> setPropertyCalls)
        {
            ArgumentNullException.ThrowIfNull(setPropertyCalls);
            var query = Entities.Where(predict);
            if (IsInMemory)
                return MarkForRefresh(await MemoryBatch.UpdateAsync(_dbContext, query, setPropertyCalls).ConfigureAwait(false));

            try
            {
                var affected = await query.ExecuteUpdateAsync(builder =>
                {
                    setPropertyCalls(builder);
                    // 仅执行一次调用方委托，避免重复计算值或触发副作用。
                    if (builder.BuildSettersExpression().Expressions.Count == 0)
                        throw new EmptyUpdateException();
                }).ConfigureAwait(false);
                return MarkForRefresh(affected);
            }
            catch (EmptyUpdateException)
            {
                return 0;
            }
        }

        private sealed class EmptyUpdateException : Exception
        {
        }
#endif

        public virtual async Task<int> UpdateAsync(IEnumerable<TEntity> entity, bool submit = false)
        {
            _dbContext.Set<TEntity>().UpdateRange(entity);
            if (submit)
                return await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            return 1;
        }

        public virtual async Task<int> DeleteAsync(TEntity entity, bool submit = false)
        {
            _dbContext.Set<TEntity>().Remove(entity);
            if (submit)
                return await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            return 1;
        }

        public virtual async Task<int> DeleteAsync(IEnumerable<TEntity> entity, bool submit = false)
        {
            _dbContext.Set<TEntity>().RemoveRange(entity);
            if (submit)
                return await _dbContext.SaveChangesAsync().ConfigureAwait(false);

            return 1;
        }

        public virtual async Task<int> DeleteAsync(Expression<Func<TEntity, bool>> expression)
        {
            var query = Entities.Where(expression);
#if NET7_0_OR_GREATER
            if (!IsInMemory)
                return MarkForRefresh(await query.ExecuteDeleteAsync().ConfigureAwait(false));
#endif
            // .NET 6 的关系型仓储已重写此方法。直接构造基础仓储时也不能提交其他改动。
            return MarkForRefresh(await IsolatedChanges.DeleteAsync(_dbContext, query).ConfigureAwait(false));
        }

#if NET7_0_OR_GREATER
        // 基础包不依赖 InMemory 程序集，其他提供程序均使用自己的原生批量命令。
        private bool IsInMemory => _dbContext.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory";
#endif

        internal int MarkForRefresh(int affected)
        {
            if (affected == 0) return 0;
            foreach (var entry in _dbContext.ChangeTracker.Entries<TEntity>())
            {
                if (entry.State == EntityState.Unchanged)
                    RefreshOnRead.GetOrCreateValue(entry.Entity);
            }
            return affected;
        }

        #endregion

        private IQueryable<TEntity> GetQueryable(bool isTracking = false)
        {
            return isTracking ? Entities : EntitiesNoTacking;
        }
    }
}