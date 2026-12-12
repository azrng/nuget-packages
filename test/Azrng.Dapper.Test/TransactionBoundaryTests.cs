using Azrng.Dapper.Repository;
using System.Data;
using System.Diagnostics.CodeAnalysis;

namespace Azrng.Dapper.Test;

public class TransactionBoundaryTests
{
    [Fact]
    public void SyncMethod_RejectsAsyncDelegatesBeforeStartingTransaction()
    {
        var connection = new LegacyConnection();
        var repository = new DapperRepository(connection);
        Assert.Throws<ArgumentException>(() => { _ = repository.ExecuteInTransaction(async _ => await Task.Yield()); });
        Assert.Throws<ArgumentException>(() => { _ = repository.ExecuteInTransaction(_ => ValueTask.CompletedTask); });
        Action<IDbTransaction> callback = async _ => await Task.Yield();
        Assert.Throws<ArgumentException>(() => repository.ExecuteInTransaction(callback));
        Assert.False(connection.Opened);
    }

    [Fact]
    public async Task LegacyProvider_RespectsCancellationBeforeCallbackAndCommit()
    {
        var connection = new LegacyConnection();
        var repo = new DapperRepository(connection);
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repo.ExecuteInTransactionAsync(_ => throw new InvalidOperationException(), cancellationToken: new CancellationToken(true)));
        Assert.False(connection.Opened);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repo.ExecuteInTransactionAsync(_ =>
        {
            cts.Cancel();
            return Task.CompletedTask;
        }, cancellationToken: cts.Token));
        Assert.False(connection.Committed);
        Assert.True(connection.RolledBack);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CleanupFailures_PreserveOriginalError(bool asyncCall)
    {
        var connection = new LegacyConnection { FailCleanup = true };
        var repo = new DapperRepository(connection);
        var error = new InvalidOperationException("业务失败");
        Exception? actual;
        if (asyncCall)
            actual = await Record.ExceptionAsync(() => repo.ExecuteInTransactionAsync(_ => Task.FromException(error)));
        else
            actual = Record.Exception(() => repo.ExecuteInTransaction(_ => throw error));
        Assert.Same(error, actual);
        Assert.True(connection.RolledBack);
        Assert.Equal(ConnectionState.Closed, connection.State);
        Assert.Throws<IOException>(() => repo.ExecuteInTransaction(_ => { }));
    }

    private sealed class LegacyConnection : IDbConnection, IDbTransaction
    {
        public bool Opened, Committed, RolledBack, FailCleanup;
        public IDbConnection Connection => this;
        public IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;
        public ConnectionState State { get; private set; }
        [AllowNull] public string ConnectionString { get; set; } = string.Empty;
        public int ConnectionTimeout => 0;
        public string Database => "test";
        public void Open() { Opened = true; State = ConnectionState.Open; }
        public void Close()
        {
            State = ConnectionState.Closed;
            if (FailCleanup) throw new IOException("关闭失败");
        }
        public void Dispose() { if (FailCleanup) throw new IOException("释放失败"); }
        public IDbTransaction BeginTransaction() => this;
        public IDbTransaction BeginTransaction(IsolationLevel il) => this;
        public void Commit() => Committed = true;
        public void Rollback() => RolledBack = true;
        public void ChangeDatabase(string name) => throw new NotSupportedException();
        public IDbCommand CreateCommand() => throw new NotSupportedException();
    }
}
