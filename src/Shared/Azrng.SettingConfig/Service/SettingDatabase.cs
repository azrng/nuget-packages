using Azrng.Dapper.Repository;
using Npgsql;

namespace Azrng.SettingConfig.Service;

/// <summary>
/// 由请求作用域释放配置库连接，宿主注册的其他连接不参与配置读写。
/// </summary>
internal sealed class SettingDatabase : IDisposable
{
    private readonly NpgsqlConnection _connection;

    public SettingDatabase(string? connectionString)
    {
        _connection = new NpgsqlConnection(connectionString);
        Repository = new DapperRepository(_connection);
    }

    public IDapperRepository Repository { get; }

    public void Dispose() => _connection.Dispose();
}
