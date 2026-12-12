using Azrng.Dapper.Repository;

namespace Azrng.Dapper.Test;

/// <summary>
/// 执行功能测试
/// </summary>
public class ExecuteTests
{
    private readonly IDapperRepository _dapperRepository;

    public ExecuteTests(IDapperRepository dapperRepository)
    {
        _dapperRepository = dapperRepository;
    }

    [PostgresFact]
    public async Task TestInsertUserAsync()
    {
        // Arrange
        var account = $"insert_{DateTime.Now.Ticks}";
        var user = new User
        {
            Account = account,
            PassWord = "password123",
            Name = "Test User",
            Sex = 1,
            Credit = 100.0,
            GroupId = 1,
            Creater = "system",
            CreateTime = DateTime.Now,
            Modifyer = "system",
            ModifyTime = DateTime.Now,
            Deleted = false,
            Disabled = false
        };

        var sql = @"
            INSERT INTO example.""user""
            (account, pass_word, name, sex, credit, group_id, creater, create_time, modifyer, modify_time, deleted, disabled)
            VALUES
            (@Account, @PassWord, @Name, @Sex, @Credit, @GroupId, @Creater, @CreateTime, @Modifyer, @ModifyTime, @Deleted, @Disabled)";

        // Act
        var result = await _dapperRepository.ExecuteAsync(sql, user);

        // Assert
        Assert.Equal(1, result);

        // Cleanup
        await _dapperRepository.ExecuteAsync(@"UPDATE example.""user"" SET deleted = true WHERE account = @Account", new { Account = account });
    }

    [PostgresFact]
    public async Task TestUpdateUserAsync()
    {
        var id = await InsertTestRowAsync();
        var result = await _dapperRepository.ExecuteAsync(
            @"UPDATE example.""user"" SET name = @name WHERE id = @id AND deleted = false",
            new { id, name = "Updated Name" });
        Assert.Equal(1, result);
        await _dapperRepository.ExecuteAsync(@"UPDATE example.""user"" SET deleted = true WHERE id = @id", new { id });
    }

    [PostgresFact]
    public async Task TestDeleteUserAsync()
    {
        var id = await InsertTestRowAsync();
        var result = await _dapperRepository.ExecuteAsync(
            @"UPDATE example.""user"" SET deleted = true WHERE id = @id AND deleted = false", new { id });
        Assert.Equal(1, result);
    }

    private Task<long> InsertTestRowAsync()
    {
        return _dapperRepository.ExecuteScalarAsync<long>(
            @"INSERT INTO example.""user""
              (account, pass_word, name, sex, credit, group_id, create_time, modify_time, deleted, disabled)
              VALUES (@account, '', 'test', 1, 0, 1, now(), now(), false, false) RETURNING id",
            new { account = $"test_{Guid.NewGuid():N}" });
    }

    [PostgresFact]
    public void TestExecute_Sync()
    {
        // Arrange
        var account = $"test_{DateTime.Now.Ticks}";
        var user = new User
        {
            Account = account,
            PassWord = "password123",
            Name = "Sync Test User",
            Sex = 1,
            Credit = 100.0,
            GroupId = 1,
            Creater = "system",
            CreateTime = DateTime.Now,
            Modifyer = "system",
            ModifyTime = DateTime.Now,
            Deleted = false,
            Disabled = false
        };

        var sql = @"
            INSERT INTO example.""user""
            (account, pass_word, name, sex, credit, group_id, creater, create_time, modifyer, modify_time, deleted, disabled)
            VALUES
            (@Account, @PassWord, @Name, @Sex, @Credit, @GroupId, @Creater, @CreateTime, @Modifyer, @ModifyTime, @Deleted, @Disabled)";

        // Act
        var result = _dapperRepository.Execute(sql, user);

        // Assert
        Assert.Equal(1, result);

        // Cleanup
        _dapperRepository.Execute(@"UPDATE example.""user"" SET deleted = true WHERE account = @Account", new { Account = account });
    }
}
