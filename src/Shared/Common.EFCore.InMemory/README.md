# Common.EFCore.InMemory

为 EF Core 内存数据库提供仓储和工作单元注册，支持 .NET 6 至 10。

## 安装

```bash
dotnet add package Common.EFCore.InMemory --version 1.8.0
```

## 快速开始

### 操作例子

```csharp
services.AddEntityFramework<AuthDbContext>("sample");
```

在普通请求中使用 `IBaseRepository<Customer, AuthDbContext>` 和 `IUnitOfWork<AuthDbContext>`。写入后调用 `SaveChangesAsync()`。

## 服务端 Blazor

同一个上下文改用以下工厂注册。组件注入 `IUnitOfWorkFactory<AuthDbContext>`，每次操作独立创建和释放工作单元。

```csharp
using Azrng.EFCore;
using Microsoft.Extensions.DependencyInjection;

builder.Services.AddEntityFrameworkFactory<AuthDbContext>("sample").AddBlazorUnitOfWork<AuthDbContext>();
```

```csharp
await using var work = await factory.CreateAsync();
var count = await work.GetRepository<Customer>().CountAsync();
```

[实体映射、事务、分页和完整组件示例](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore/README.md)

## 适用范围

内存数据库用于基础行为测试。.NET 7 及以上支持对直接映射的非主键标量属性使用 `SetProperty`，值表达式在内存中计算。关系型事务、原生 SQL、数据库函数和方言差异请使用对应的真实数据库验证。

## 1.8.0

- 支持服务端 Blazor 工作单元工厂，支持在独立更改集中按条件删除和批量更新标量属性，保留未提交的更改。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore.InMemory/CHANGELOG.md)
