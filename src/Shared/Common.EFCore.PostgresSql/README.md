# Common.EFCore.PostgresSql

为 PostgreSQL 提供 EF Core 仓储和工作单元注册，支持 .NET 6 至 10。

## 安装

```bash
dotnet add package Common.EFCore.PostgresSql --version 1.9.0
```

## 快速开始

### 操作例子

```csharp
services.AddEntityFramework<AuthDbContext>(options =>
{
    options.ConnectionString = Configuration["DbConfig:Npgsql:ConnectionString"];
    options.Schema = "auth";
});
```

在普通请求中使用 `IBaseRepository<Customer, AuthDbContext>` 和 `IUnitOfWork<AuthDbContext>`。写入后调用 `SaveChangesAsync()`。

### SQL 日志输出

包复用宿主应用 DI 中的 `ILoggerFactory`。如需在控制台打印 EF Core 执行的 SQL，请在宿主应用 `Program.cs` 中配置日志：

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

builder.Logging.AddFilter(DbLoggerCategory.Database.Command.Name, LogLevel.Information);
builder.Logging.AddConsole();
```

如果只想通过 `appsettings.json` 控制日志级别，可配置：

```json
{
  "Logging": {
    "LogLevel": {
      "Microsoft.EntityFrameworkCore.Database.Command": "Information"
    }
  }
}
```

## 服务端 Blazor

同一个上下文改用以下工厂注册。组件注入 `IUnitOfWorkFactory<AuthDbContext>`，每次操作独立创建和释放工作单元。

```csharp
using Azrng.EFCore;
using Microsoft.Extensions.DependencyInjection;

builder.Services.AddEntityFrameworkFactory<AuthDbContext>(options =>
{
    options.ConnectionString = connectionString;
    options.Schema = "auth";
}).AddBlazorUnitOfWork<AuthDbContext>();
```

```csharp
await using var work = await factory.CreateAsync();
var count = await work.GetRepository<Customer>().CountAsync();
```

[实体映射、事务、分页和完整组件示例](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore/README.md)

## 实库测试

使用两个独立的空测试库。第一个库执行 `test/Common.EFCore.PostgreSql.Test/InitScript/SingleDb.txt` 中的建表和种子数据脚本。第二个库只需相同的表结构。测试会修改种子记录，请使用专用测试库。

在测试进程中设置 `COMMON_EFCORE_PG_CONNECTION`，双库测试还需设置 `COMMON_EFCORE_PG_SECOND_CONNECTION`。缺少连接串时自动跳过对应实库用例。不要将凭据提交到仓库。

```bash
dotnet test test/Common.EFCore.PostgreSql.Test/Common.EFCore.PostgreSql.Test.csproj
```

## 1.9.0

- 支持服务端 Blazor 工作单元工厂。隔离不同上下文的 Schema 与审计字段，修复 .NET 6 批处理及工作单元条件删除误提交。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore.PostgresSql/CHANGELOG.md)
