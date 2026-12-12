using Azrng.DistributeLock.PostgreSql;
using Azrng.DistributeLock.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Azrng.DistributeLock.Pgsql.Test;

/// <summary>
/// 注册参数校验测试
/// </summary>
public class RegistrationValidationTest
{
    [Fact]
    public void RepeatedRegistrationKeepsFirstSettings()
    {
        var services = new ServiceCollection();
        services.AddDbLockProvider("Host=localhost", table: "first");
        services.AddDbLockProvider("Host=localhost", table: "second");
        Assert.Single(services.Where(x => x.ServiceType == typeof(ILockProvider)));
        using var container = services.BuildServiceProvider();
        Assert.Equal("first", container.GetRequiredService<IOptions<DbLockOptions>>().Value.Table);
    }

    /// <summary>
    /// 空连接字符串注册时直接抛出异常
    /// </summary>
    [Fact]
    public void EmptyConnectionString_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddDbLockProvider(""));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddDbLockProvider("  "));
    }

    /// <summary>
    /// 空 schema 或 table 注册时直接抛出异常
    /// </summary>
    [Fact]
    public void EmptySchemaOrTable_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new ServiceCollection().AddDbLockProvider("Host=localhost", schema: " "));
        Assert.Throws<ArgumentException>(() =>
            new ServiceCollection().AddDbLockProvider("Host=localhost", table: ""));
    }
}
