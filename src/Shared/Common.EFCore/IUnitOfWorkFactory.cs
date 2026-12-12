using Microsoft.EntityFrameworkCore;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.EFCore;

/// <summary>
/// 为服务端 Blazor 等长生命周期服务按操作创建工作单元。
/// </summary>
/// <typeparam name="TContext">已注册上下文工厂的数据库上下文类型。</typeparam>
public interface IUnitOfWorkFactory<TContext> where TContext : DbContext
{
    /// <summary>
    /// 创建拥有独立上下文的工作单元。调用方应使用 await using 释放，并显式保存更改。
    /// </summary>
    /// <param name="cancellationToken">取消创建上下文的令牌。</param>
    Task<UnitOfWork<TContext>> CreateAsync(CancellationToken cancellationToken = default);
}
