using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Threading;
using System.Threading.Tasks;

namespace Azrng.EFCore;

internal sealed class UnitOfWorkFactory<TContext> : IUnitOfWorkFactory<TContext> where TContext : DbContext
{
    private readonly IDbContextFactory<TContext> _contextFactory;
    private readonly ILogger<UnitOfWork<TContext>> _logger;

    public UnitOfWorkFactory(IDbContextFactory<TContext> contextFactory, ILogger<UnitOfWork<TContext>> logger)
    {
        _contextFactory = contextFactory;
        _logger = logger;
    }

    public async Task<UnitOfWork<TContext>> CreateAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        return new UnitOfWork<TContext>(context, _logger, ownsContext: true);
    }
}
