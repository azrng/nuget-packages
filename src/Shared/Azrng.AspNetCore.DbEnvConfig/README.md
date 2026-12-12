## Azrng.AspNetCore.DbEnvConfig

这是一个基于 ASP.NET Core 的数据库环境配置库，允许从数据库中读取配置信息并将其集成到标准的 IConfiguration 系统中。

### 功能特性

- 从数据库加载配置项到 IConfiguration
- 支持自动刷新配置（可配置刷新间隔）
- 支持 JSON 格式的复杂配置值
- 支持多种数据库（通过自定义连接）
- 自动创建配置表结构
- 支持 PostgreSQL、SQL Server、MySQL 等关系型数据库
- 线程安全的配置访问
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0

### 安装

通过 NuGet 安装:

```
Install-Package Azrng.AspNetCore.DbEnvConfig
```

或通过 .NET CLI:

```
dotnet add package Azrng.AspNetCore.DbEnvConfig --version 2.0.1
```

### 使用方法

#### 基本配置

在 Program.cs 中添加数据库配置提供程序：

```c#
var builder = WebApplication.CreateBuilder(args);

// 添加数据库配置提供程序
builder.Configuration.AddDbConfiguration(options =>
{
    // 设置数据库连接工厂
    options.CreateDbConnection = () => new NpgsqlConnection(connectionString);

    // 设置表名（对于PostgreSQL可以指定schema）
    options.TableName = "config.system_config";

    // 设置键和值的列名
    options.ConfigKeyField = "code";
    options.ConfigValueField = "value";

    // 启用自动刷新，默认为true
    options.ReloadOnChange = true;

    // 设置刷新间隔，默认5秒
    options.ReloadInterval = TimeSpan.FromSeconds(10);

    // 添加筛选条件（可选）
    options.FilterWhere = " AND is_delete = false";
});
```

#### 数据库表结构

默认情况下，组件会尝试创建如下结构的表：

```sql
-- PostgreSQL 示例
CREATE TABLE config.system_config (
    id SERIAL PRIMARY KEY,
    code VARCHAR(50) NOT NULL,        -- 配置键
    value VARCHAR(2000) NOT NULL,     -- 配置值
    is_delete BOOLEAN NOT NULL        -- 删除标记
);
```

如果需要自定义表结构，可以实现 [IScriptService](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.AspNetCore.DbEnvConfig/IScriptService.cs) 接口并传入：

```c#
builder.Configuration.AddDbConfiguration(
    options => {
        // 配置选项...
        options.CreateDbConnection = () => new NpgsqlConnection(connectionString);
    },
    new CustomScriptService() // 自定义脚本服务
);
```

#### 配置值格式

该库支持多种配置值格式：

1. 简单字符串值：
   ```
   Key: "AppName"
   Value: "MyApplication"
   ```

2. JSON 数组：
   ```
   Key: "AllowedHosts"
   Value: "[\"localhost\", \"example.com\"]"
   ```

3. JSON 对象：
   ```
   Key: "Database"
   Value: "{\"ConnectionString\": \"...\", \"Timeout\": 30}"
   ```

在代码中使用配置：

```c#
public class MyService
{
    private readonly IConfiguration _configuration;

    public MyService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public void DoSomething()
    {
        // 读取简单配置
        var appName = _configuration["AppName"];

        // 读取数组配置
        var allowedHosts = _configuration.GetSection("AllowedHosts").Get<string[]>();

        // 读取对象配置
        var dbConfig = _configuration.GetSection("Database").Get<DatabaseConfig>();
    }
}
```

#### 自定义脚本服务

如果需要支持不同的数据库或表结构，可以实现 [IScriptService](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.AspNetCore.DbEnvConfig/IScriptService.cs) 接口：

```c#
public class CustomScriptService : IScriptService
{
    public string GetInitTableScript(string tableName, string field, string value, string? schema = null)
    {
        // 返回创建表的SQL脚本
        return $@"
            CREATE TABLE IF NOT EXISTS {tableName} (
                Id INT IDENTITY(1,1) PRIMARY KEY,
                {field} NVARCHAR(50) NOT NULL,
                {value} NVARCHAR(MAX) NOT NULL,
                IsDelete BIT NOT NULL DEFAULT 0
            )";
    }

    public string GetInitTableDataScript()
    {
        // 返回初始化数据的SQL脚本（可选）
        return string.Empty;
    }
}
```

### 配置选项说明

| 属性 | 说明 | 默认值 |
|------|------|--------|
| CreateDbConnection | 数据库连接工厂函数 | 必填 |
| TableName | 表名（支持schema，如 config.system_config） | "config.system_config" |
| ConfigKeyField | 配置键字段名 | "code" |
| ConfigValueField | 配置值字段名 | "value" |
| ReloadOnChange | 是否启用自动刷新 | true |
| ReloadInterval | 刷新间隔 | 5秒 |
| FilterWhere | SQL查询筛选条件 | 空 |
| IsConsoleQueryLog | 是否输出查询日志 | true |

### 依赖包

- Microsoft.Extensions.Configuration
- Microsoft.Extensions.Logging.Abstractions
- System.Text.Json（.NET 框架内置，net6+ 无需显式引用）

### 注意事项

1. 确保数据库连接字符串正确配置
2. 表必须包含配置键和值两个字段
3. 启用自动刷新时，间隔范围为 1 至 4294967294 毫秒。加载期间仍可读取上次完整配置。数据库错误或超时时保留旧配置，单次加载或订阅回调异常不影响下一轮。
4. 复杂JSON配置会被展开为层次结构
5. 组件会尝试自动创建表结构，但可能需要数据库用户具有相应权限
6. 每次 `ConfigurationBuilder.Build()` 都会创建新的 `DbConfigurationProvider`，释放旧的 `IConfigurationRoot` 后可以安全地再次构建
7. 释放时停止轮询并等待最多 5 秒。已经开始的阻塞查询可能稍后结束，结果将被丢弃。
8. **SQL 注入安全**：`FilterWhere`、`TableName`、`ConfigKeyField`、`ConfigValueField` 等参数会以原始字符串拼接进 SQL 语句，**不会参数化**。请仅使用编译期静态字面量，切勿来自用户输入、请求参数或其它不可信来源，否则会引入 SQL 注入风险。

### 版本更新记录

* 2.0.1
  * 修复刷新失败清空配置、异常后停止轮询、查询阻塞读取和重复规范化丢失 Schema 的问题，增加刷新间隔校验。

* 2.0.0
  * 【破坏性】统一命名：`DBConfigOptions` → `DbConfigOptions`，`ParamVerify()` → `Normalize()`，`DefaultScriptService` → `PostgreSqlScriptService`，相关源文件名同步改为 `Db` 前缀
  * 修复 `Dispose` 模式缺陷：移除无效终结器，真正释放 `ReaderWriterLockSlim`
  * 后台轮询线程改为可取消（`PeriodicTimer` + `CancellationToken`），Dispose 后能及时停止，不再出现「释放后仍执行一次 Load」
  * 修复同一 `ConfigurationBuilder` 释放后再次 `Build()` 复用已释放 Provider 的问题
  * 修复 Dispose 等待后台刷新超时后仍释放读写锁的并发边界
  * 初始化与加载异常改用 `ILogger` 记录，不再静默吞掉所有异常或写到 Console
  * `AddDbConfiguration` 新增可选 `ILogger?` 参数
  * 移除冗余的 `System.Data.Common` / `System.Text.Json` 包引用（net6+ 框架已内置）
* 1.2.0
  * 改进了参数验证，添加了详细的错误消息和参数名
* 1.1.0
  * 添加 net7.0 目标框架
* 1.0.0
  * 支持 .NET 6/8/9/10，基本功能
