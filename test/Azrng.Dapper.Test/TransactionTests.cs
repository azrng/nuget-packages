using Azrng.Dapper.Repository;
using System.Data;
using Microsoft.Extensions.Logging;

namespace Azrng.Dapper.Test;

/// <summary>
/// 事务操作测试
/// </summary>
public class TransactionTests
{
    private readonly IDapperRepository _dapperRepository;

    private readonly IDbConnection _connection;

    public TransactionTests(IDapperRepository dapperRepository, IDbConnection connection)
    {
        _connection = connection;
        _dapperRepository = dapperRepository;
    }

    [PostgresFact]
    public async Task Logs_ExcludeSqlAndExceptionText()
    {
        var logger = new RecordingLogger();
        var repository = new DapperRepository(_connection, logger);
        var marker = Guid.NewGuid().ToString("N");
        Assert.Equal(marker, repository.ExecuteScalar<string>($"SELECT '{marker}'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
            repository.ExecuteAsync($"SELECT '{marker}'::integer"));

        Assert.Contains(logger.Lines, line => line.Contains("ExecuteScalar"));
        Assert.Contains(logger.Lines, line => line.Contains("PostgresException"));
        Assert.DoesNotContain(logger.Lines, line => line.Contains(marker));
    }

    [PostgresFact]
    public async Task Transaction_RestoresInitialConnectionState()
    {
        Assert.Equal(ConnectionState.Closed, _connection.State);
        _dapperRepository.ExecuteInTransaction(_ => { });
        Assert.Equal(ConnectionState.Closed, _connection.State);
        await _dapperRepository.ExecuteInTransactionAsync(_ => Task.FromResult(42));
        Assert.Equal(ConnectionState.Closed, _connection.State);

        _connection.Open();
        await _dapperRepository.ExecuteInTransactionAsync(_ => Task.CompletedTask);
        Assert.Equal(ConnectionState.Open, _connection.State);
        _dapperRepository.ExecuteInTransaction(_ => 42);
        Assert.Equal(ConnectionState.Open, _connection.State);
    }

    [PostgresFact]
    public async Task Transaction_CancellationDuringFailure_PreservesOriginalError()
    {
        using var source = new CancellationTokenSource();
        var failure = new InvalidOperationException("业务失败");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dapperRepository.ExecuteInTransactionAsync(transaction =>
            {
                source.Cancel();
                return Task.FromException(failure);
            }, cancellationToken: source.Token));

        Assert.Same(failure, error);
        Assert.Equal(ConnectionState.Closed, _connection.State);
    }

    [PostgresFact]
    public void Transaction_RollbackFailure_PreservesOriginalError()
    {
        var failure = new InvalidOperationException("业务失败");
        var error = Assert.Throws<InvalidOperationException>(() =>
            _dapperRepository.ExecuteInTransaction(transaction =>
            {
                // 事务已经结束，再次回滚会失败。
                transaction.Rollback();
                throw failure;
            }));
        Assert.Same(failure, error);
        Assert.Equal(ConnectionState.Closed, _connection.State);
    }

    [PostgresFact]
    public async Task TestExecuteInTransactionAsync_Commit()
    {
        // Arrange
        var account = $"trans_commit_{DateTime.Now.Ticks}";

        // Act
        await _dapperRepository.ExecuteInTransactionAsync(async transaction =>
        {
            var sql = @"INSERT INTO example.""user""
                        (account, pass_word, name, sex, credit, group_id, creater, create_time, modifyer, modify_time, deleted, disabled)
                        VALUES
                        (@Account, @PassWord, @Name, @Sex, @Credit, @GroupId, @Creater, @CreateTime, @Modifyer, @ModifyTime, @Deleted, @Disabled)";

            var user = new User
            {
                Account = account,
                PassWord = "password123",
                Name = "Transaction Test",
                Sex = 1,
                Credit = 100.0,
                GroupId = 1,
                Creater = "test",
                CreateTime = DateTime.Now,
                Modifyer = "test",
                ModifyTime = DateTime.Now,
                Deleted = false,
                Disabled = false
            };

            await _dapperRepository.ExecuteAsync(sql, user, transaction);
        });

        // Assert - 验证数据已插入
        var checkSql = @"SELECT COUNT(*) FROM example.""user"" WHERE account = @Account AND deleted = false";
        var count = await _dapperRepository.ExecuteScalarAsync<int>(checkSql, new { Account = account });
        Assert.Equal(1, count);

        // Cleanup
        await _dapperRepository.ExecuteAsync(@"UPDATE example.""user"" SET deleted = true WHERE account = @Account", new { Account = account });
    }

    [PostgresFact]
    public async Task TestExecuteInTransactionAsync_WithResult()
    {
        // Arrange & Act
        var count = await _dapperRepository.ExecuteInTransactionAsync(async transaction =>
        {
            var sql = @"SELECT COUNT(*) FROM example.""user"" WHERE deleted = false";
            return await _dapperRepository.ExecuteScalarAsync<int>(sql, transaction: transaction);
        });

        // Assert
        Assert.True(count >= 0);
    }

    [PostgresFact]
    public async Task TestExecuteInTransactionAsync_RollbackOnError()
    {
        // Arrange
        var account = $"trans_rollback_{DateTime.Now.Ticks}";
        var exceptionThrown = false;

        // Act
        try
        {
            await _dapperRepository.ExecuteInTransactionAsync(async transaction =>
            {
                var sql = @"INSERT INTO example.""user""
                            (account, pass_word, name, sex, credit, group_id, creater, create_time, modifyer, modify_time, deleted, disabled)
                            VALUES
                            (@Account, @PassWord, @Name, @Sex, @Credit, @GroupId, @Creater, @CreateTime, @Modifyer, @ModifyTime, @Deleted, @Disabled)";

                var user = new User
                {
                    Account = account,
                    PassWord = "password123",
                    Name = "Transaction Test",
                    Sex = 1,
                    Credit = 100.0,
                    GroupId = 1,
                    Creater = "test",
                    CreateTime = DateTime.Now,
                    Modifyer = "test",
                    ModifyTime = DateTime.Now,
                    Deleted = false,
                    Disabled = false
                };

                await _dapperRepository.ExecuteAsync(sql, user, transaction);

                // 故意抛出异常，测试回滚
                throw new InvalidOperationException("Test rollback");
            });
        }
        catch (InvalidOperationException)
        {
            exceptionThrown = true;
        }

        // Assert
        Assert.True(exceptionThrown);

        // 验证数据未插入（已回滚）
        var checkSql = @"SELECT COUNT(*) FROM example.""user"" WHERE account = @Account AND deleted = false";
        var count = await _dapperRepository.ExecuteScalarAsync<int>(checkSql, new { Account = account });
        Assert.Equal(0, count);
    }

    [PostgresFact]
    public void TestExecuteInTransaction_Sync()
    {
        // Arrange
        var account = $"trans_sync_{DateTime.Now.Ticks}";

        // Act
        _dapperRepository.ExecuteInTransaction(transaction =>
        {
            var sql = @"INSERT INTO example.""user""
                        (account, pass_word, name, sex, credit, group_id, creater, create_time, modifyer, modify_time, deleted, disabled)
                        VALUES
                        (@Account, @PassWord, @Name, @Sex, @Credit, @GroupId, @Creater, @CreateTime, @Modifyer, @ModifyTime, @Deleted, @Disabled)";

            var user = new User
            {
                Account = account,
                PassWord = "password123",
                Name = "Sync Transaction Test",
                Sex = 1,
                Credit = 100.0,
                GroupId = 1,
                Creater = "test",
                CreateTime = DateTime.Now,
                Modifyer = "test",
                ModifyTime = DateTime.Now,
                Deleted = false,
                Disabled = false
            };

            _dapperRepository.Execute(sql, user, transaction);
        });

        // Assert
        var checkSql = @"SELECT COUNT(*) FROM example.""user"" WHERE account = @Account AND deleted = false";
        var count = _dapperRepository.ExecuteScalar<int>(checkSql, new { Account = account });
        Assert.Equal(1, count);

        // Cleanup
        _dapperRepository.Execute(@"UPDATE example.""user"" SET deleted = true WHERE account = @Account", new { Account = account });
    }

    [PostgresFact]
    public void TestExecuteInTransaction_WithResult_Sync()
    {
        // Arrange & Act
        var count = _dapperRepository.ExecuteInTransaction(transaction =>
        {
            var sql = @"SELECT COUNT(*) FROM example.""user"" WHERE deleted = false";
            return _dapperRepository.ExecuteScalar<int>(sql, transaction: transaction);
        });

        // Assert
        Assert.True(count >= 0);
    }

    [PostgresFact]
    public void TestExecuteInTransaction_WithIsolationLevel()
    {
        // Arrange
        var account = $"trans_isolation_{DateTime.Now.Ticks}";

        // Act
        _dapperRepository.ExecuteInTransaction(transaction =>
        {
            var sql = @"INSERT INTO example.""user""
                        (account, pass_word, name, sex, credit, group_id, creater, create_time, modifyer, modify_time, deleted, disabled)
                        VALUES
                        (@Account, @PassWord, @Name, @Sex, @Credit, @GroupId, @Creater, @CreateTime, @Modifyer, @ModifyTime, @Deleted, @Disabled)";

            var user = new User
            {
                Account = account,
                PassWord = "password123",
                Name = "Isolation Level Test",
                Sex = 1,
                Credit = 100.0,
                GroupId = 1,
                Creater = "test",
                CreateTime = DateTime.Now,
                Modifyer = "test",
                ModifyTime = DateTime.Now,
                Deleted = false,
                Disabled = false
            };

            _dapperRepository.Execute(sql, user, transaction);
        }, System.Data.IsolationLevel.Serializable);

        // Assert
        var checkSql = @"SELECT COUNT(*) FROM example.""user"" WHERE account = @Account AND deleted = false";
        var count = _dapperRepository.ExecuteScalar<int>(checkSql, new { Account = account });
        Assert.Equal(1, count);

        // Cleanup
        _dapperRepository.Execute(@"UPDATE example.""user"" SET deleted = true WHERE account = @Account", new { Account = account });
    }

    private sealed class RecordingLogger : ILogger<DapperRepository>
    {
        public List<string> Lines { get; } = new();
        IDisposable? ILogger.BeginScope<TState>(TState state) => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                                Func<TState, Exception?, string> formatter)
        {
            Lines.Add(formatter(state, exception) + exception);
        }
    }
}
