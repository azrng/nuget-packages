using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.EFCore;

internal sealed class UnitOfWorkFactory<TContext> : IUnitOfWorkFactory<TContext> where TContext : DbContext
{
    private readonly IDbContextFactory<TContext> _contextFactory;
    private readonly ILogger<UnitOfWork<TContext>> _logger;

#if NET8_0_OR_GREATER
    private readonly Action<DbContext> _bindScope;
#endif

    public UnitOfWorkFactory(IDbContextFactory<TContext> contextFactory, ILogger<UnitOfWork<TContext>> logger,
        IServiceProvider services)
    {
        _contextFactory = contextFactory;
        _logger = logger;
#if NET8_0_OR_GREATER
        // 审计包可选。只传递当前工作单元的会话，不更改宿主上下文工厂的生命周期。
        if (services is IKeyedServiceProvider)
            _bindScope = services.GetKeyedService<Action<DbContext>>("Azrng.EFCore.AutoAudit.BindScope");
#endif
    }

    public async Task<UnitOfWork<TContext>> CreateAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        try
        {
#if NET8_0_OR_GREATER
            _bindScope?.Invoke(context);
#endif
            return new UnitOfWork<TContext>(context, _logger, ownsContext: true);
        }
        catch
        {
            await context.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}
