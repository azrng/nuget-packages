# Common.EFCore.MySQL

为 MySQL 提供 EF Core 仓储和工作单元注册，支持 .NET 6 至 10。

## 安装

```bash
dotnet add package Common.EFCore.MySQL --version 1.9.0
```

## 快速开始

### 操作例子

```csharp
services.AddEntityFramework<AuthDbContext>(options =>
{
    options.ConnectionString = connectionString;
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

builder.Services.AddEntityFrameworkFactory<AuthDbContext>(options => options.ConnectionString = connectionString)
    .AddBlazorUnitOfWork<AuthDbContext>();
```

```csharp
await using var work = await factory.CreateAsync();
var count = await work.GetRepository<Customer>().CountAsync();
```

[实体映射、事务、分页和完整组件示例](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore/README.md)

注册时会连接数据库探测服务端版本，请确保此时连接可用。

## 1.9.0

- 支持服务端 Blazor 工作单元工厂和独立模型配置。修复 .NET 6 批处理依赖、条件删除和原生 SQL 事务绑定。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore.MySQL/CHANGELOG.md)
