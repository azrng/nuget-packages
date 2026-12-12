# Common.EFCore

[![NuGet](https://img.shields.io/nuget/v/Common.EFCore.svg)](https://www.nuget.org/packages/Common.EFCore)

一个功能完善的 Entity Framework Core 扩展库，提供了 Repository 模式、Unit of Work 模式，并针对 PostgreSQL 进行了优化，适合企业级应用开发。

## 特性

- **服务端 Blazor** - 按操作创建独立工作单元，支持并发操作
- **Repository 模式** - 提供通用的增删改查接口
- **Unit of Work 模式** - 统一管理事务和数据库操作
- **多 DbContext 支持** - 可在同一应用中使用多个数据库上下文
- **实体基类** - 提供常用的基础实体类型（带主键、审计字段等）
- **ID 生成策略** - 使用 `Azrng.Core.Helpers.Snowflake` 生成分布式 ID
- **PostgreSQL 优化** - 针对 PostgreSQL 的专门支持和优化
- **条件批量更新** - .NET 10+ 支持条件属性更新
- **原生 SQL 支持** - 支持执行任意 SQL 查询
- **分页查询** - 多种分页查询方式

## 支持的 .NET 版本

- .NET 6.0
- .NET 7.0
- .NET 8.0
- .NET 9.0
- .NET 10.0

## 安装

### 基础包

```bash
dotnet add package Common.EFCore --version 1.9.1
```

### PostgreSQL 数据库支持

```bash
dotnet add package Common.EFCore.PostgresSql --version 1.9.0
```

## 快速开始

以下示例使用 PostgreSQL。准备好连接字符串和对应的数据库表，将下列命名空间引入使用这些类型的文件。

```csharp
using Azrng.Core.Extension;
using Azrng.Core.Requests;
using Azrng.EFCore;
using Azrng.EFCore.Entities;
using Azrng.EFCore.EntityTypeConfigurations;
using Azrng.EFCore.Extensions;
using Azrng.EFCore.PostgresSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
```

使用服务端 Blazor 时，第一步请改用下文的[工厂注册](#服务端-blazor)。

### 1. 配置服务

在 `Startup.cs` 或 `Program.cs` 中配置服务：

```csharp
// 配置 EF Core 和 DbContext
builder.Services.AddEntityFramework<OpenDbContext>(config =>
{
    config.ConnectionString = builder.Configuration["ConnectionStrings:Default"];
    config.Schema = "public"; // PostgreSQL Schema
    config.WorkId = 1; // 分布式部署时为每个节点分配唯一编号
})
.AddUnitOfWork<OpenDbContext>();
```

### 2. 创建实体类

#### 使用基础实体类

```csharp
/// <summary>
/// 用户信息
/// </summary>
public class User : IdentityBaseEntity
{
    private User() { }

    public User(string account, string password, bool isValid) : this()
    {
        Account = account;
        Password = password;
        IsValid = isValid;
        UserName = account;
        CreateTime = DateTime.Now.ToUnspecifiedDateTime();
    }

    /// <summary>
    /// 账号
    /// </summary>
    public string Account { get; set; }

    /// <summary>
    /// 密码
    /// </summary>
    public string Password { get; set; }

    /// <summary>
    /// 创建时间
    /// </summary>
    public DateTime CreateTime { get; set; }

    /// <summary>
    /// 用户名
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// 是否有效
    /// </summary>
    public bool IsValid { get; set; }
}
```

#### 可用的实体基类

| 基类                                   | 说明         | 包含字段                                                                |
|--------------------------------------|------------|---------------------------------------------------------------------|
| `IdentityBaseEntity`                 | 带主键的基础实体   | `Id`                                                                |
| `IdentityBaseEntity<TKey>`           | 泛型主键的基础实体  | `Id`                                                                |
| `IdentityOperatorEntity<TKey>`       | 包含审计字段的实体  | `Id`, `Creator`, `CreateTime`                                       |
| `IdentityOperatorStatusEntity<TKey>` | 包含审计和状态的实体 | `Id`, `Creator`, `CreateTime`, `Updater`, `UpdateTime`, `Deleted` |

### 3. 创建 DbContext

```csharp
public class OpenDbContext : DbContext
{
    public OpenDbContext(DbContextOptions<OpenDbContext> options)
        : base(options) { }

    public DbSet<User> Users { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
        base.OnModelCreating(modelBuilder);
    }
}
```

或者继承 `BaseDbContext`（会自动配置 `OnModelCreating`）：

```csharp
public class OpenDbContext : BaseDbContext
{
    public OpenDbContext(DbContextOptions<OpenDbContext> options)
        : base(options) { }

    public DbSet<User> Users { get; set; }
}
```

### 4. 创建实体配置（可选）

上面的示例使用无时区的创建时间。使用 PostgreSQL 时，请保留下方的时间列映射或在 DbContext 中显式配置。

```csharp
public class UserConfiguration : EntityTypeConfigurationIdentity<User, long>
{
    public override void Configure(EntityTypeBuilder<User> builder)
    {
        base.Configure(builder);

        builder.Property(e => e.CreateTime).IsUnTimeZoneDateTime();
        builder.Property(e => e.Account)
            .IsRequired()
            .HasMaxLength(50);

        builder.Property(e => e.UserName)
            .HasMaxLength(100);

        builder.HasIndex(e => e.Account).IsUnique();
    }
}
```

#### 可用的配置基类

- `EntityTypeConfigurationIdentity<T>` - 基础实体配置
- `EntityTypeConfigurationIdentity<T, TKey>` - 泛型主键实体配置
- `EntityTypeConfigurationIdentityOperator<T, TKey>` - 包含审计字段的实体配置
- `EntityTypeConfigurationIdentityOperatorStatus<T, TKey>` - 完整实体配置

### 5. 使用 Repository

```csharp
public class UserService
{
    private readonly IBaseRepository<User> _userRep;

    public UserService(IBaseRepository<User> userRep)
    {
        _userRep = userRep;
    }

    // 添加用户（自动保存）
    public async Task AddAsync(User user)
    {
        await _userRep.AddAsync(user, true);
    }

    // 获取用户
    public async Task<User?> GetByIdAsync(long id)
    {
        return await _userRep.GetByIdAsync(id);
    }

    // 查询用户
    public async Task<User?> GetByAccountAsync(string account)
    {
        return await _userRep.GetAsync(x => x.Account == account);
    }

    // 分页查询
    public async Task<(List<User> items, long total)> GetPageListAsync(int pageIndex, int pageSize)
    {
        var request = new GetPageSortRequest(pageIndex, pageSize, new[]
        {
            new SortContent(nameof(User.CreateTime), SortEnum.Desc),
            new SortContent(nameof(User.Id), SortEnum.Desc)
        });
        var page = await _userRep.GetPageListAsync(_userRep.EntitiesNoTacking, request);
        return (page.Rows, page.PageInfo.Total);
    }

    // 更新用户
    public async Task UpdateAsync(User user)
    {
        await _userRep.UpdateAsync(user, true);
    }

    // 删除用户
    public async Task DeleteAsync(long id)
    {
        await _userRep.DeleteAsync(x => x.Id == id);
    }

    // 批量删除
    public async Task DeleteByAccountAsync(string account)
    {
        await _userRep.DeleteAsync(x => x.Account == account);
    }
}
```

### 6. 使用 UnitOfWork 管理事务

下面用订单和明细演示三种事务写法。实体写入默认只改变跟踪状态，需要在提交事务前执行 `SaveChangesAsync()`。

```csharp
public class OrderService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IBaseRepository<Order> _orderRep;
    private readonly IBaseRepository<OrderItem> _orderItemRep;

    public OrderService(
        IUnitOfWork unitOfWork,
        IBaseRepository<Order> orderRep,
        IBaseRepository<OrderItem> orderItemRep)
    {
        _unitOfWork = unitOfWork;
        _orderRep = orderRep;
        _orderItemRep = orderItemRep;
    }

    // 方式1：使用 CommitTransactionAsync（Lambda表达式方式）
    public async Task CreateOrderAsync(Order order, List<OrderItem> items)
    {
        await _unitOfWork.CommitTransactionAsync(async () =>
        {
            await _orderRep.AddAsync(order);
            foreach (var item in items)
            {
                item.OrderId = order.Id;
                await _orderItemRep.AddAsync(item);
            }
            await _unitOfWork.SaveChangesAsync();
        });
    }

    // 方式2：使用 BeginTransactionScopeAsync（显式事务作用域，推荐）
    public async Task CreateOrderWithScopeAsync(Order order, List<OrderItem> items)
    {
        await using var scope = await _unitOfWork.BeginTransactionScopeAsync();
        try
        {
            await _orderRep.AddAsync(order);
            foreach (var item in items)
            {
                item.OrderId = order.Id;
                await _orderItemRep.AddAsync(item);
            }
            await _unitOfWork.SaveChangesAsync();
            await scope.CommitAsync();
        }
        catch
        {
            await scope.RollbackAsync();
            throw;
        }
    }

    // 方式3：手动管理事务
    public async Task CreateOrderAsync2(Order order, List<OrderItem> items)
    {
        await using var tran = await _unitOfWork.GetDatabase().BeginTransactionAsync();
        try
        {
            await _orderRep.AddAsync(order);
            foreach (var item in items)
            {
                item.OrderId = order.Id;
                await _orderItemRep.AddAsync(item);
            }
            await _unitOfWork.SaveChangesAsync();
            await tran.CommitAsync();
        }
        catch
        {
            await tran.RollbackAsync();
            throw;
        }
    }
}
```

## 服务端 Blazor

交互式服务端组件可以在同一会话中同时触发多个操作。为同一个上下文选择下面的工厂注册方式，避免组件长期持有仓储或上下文。连接串仅放在服务器端。

```csharp
using Azrng.EFCore;
using Microsoft.Extensions.DependencyInjection;

builder.Services.AddEntityFrameworkFactory<OpenDbContext>(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("Default");
    options.Schema = "public";
}).AddBlazorUnitOfWork<OpenDbContext>();
```

在组件中注入工厂。每次点击独立创建一个工作单元，同一次操作里的仓储共享上下文。并发操作分别调用 `CreateAsync`，查询应在释放前完成。

```razor
@using Azrng.EFCore
@inject IUnitOfWorkFactory<OpenDbContext> WorkFactory

<button @onclick="LoadAsync">查询有效用户数</button>
<p>@count</p>

@code {
    private int count;

    private async Task LoadAsync()
    {
        await using var work = await WorkFactory.CreateAsync();
        count = await work.GetRepository<User>().CountAsync(x => x.IsValid);
    }
}
```

配合 `Azrng.EFCore.AutoAudit` 1.0.1-beta2 或更高版本时，.NET 8 及以上的工作单元会关联创建它的会话，审计从该会话解析用户身份。请在会话作用域内使用并释放工作单元。

工厂支持 `CreateAsync(cancellationToken)`。可与原生 `AddDbContextFactory<OpenDbContext>()` 搭配。直接注入的普通工作单元仍为作用域服务。WebAssembly 客户端通过服务器 API 获取数据。

## 高级用法

### 多 DbContext 支持

每个上下文独立配置 Schema 和审计列。多库时应显式指定上下文类型。单泛型仓储和非泛型工作单元默认使用最后注册的上下文。

```csharp
// 配置多个 DbContext
services.AddEntityFramework<MainDbContext>(config =>
{
    config.ConnectionString = builder.Configuration["ConnectionStrings:Main"];
    config.Schema = "public";
})
.AddUnitOfWork<MainDbContext>();

services.AddEntityFramework<LogDbContext>(config =>
{
    config.ConnectionString = builder.Configuration["ConnectionStrings:Log"];
    config.Schema = "public";
})
.AddUnitOfWork<LogDbContext>();

// 使用时指定 DbContext 类型
public class MultiDbService
{
    private readonly IBaseRepository<User, MainDbContext> _userRep;
    private readonly IBaseRepository<OperationLog, LogDbContext> _logRep;
    private readonly IUnitOfWork<MainDbContext> _mainUnitOfWork;
    private readonly IUnitOfWork<LogDbContext> _logUnitOfWork;

    public MultiDbService(
        IBaseRepository<User, MainDbContext> userRep,
        IBaseRepository<OperationLog, LogDbContext> logRep,
        IUnitOfWork<MainDbContext> mainUnitOfWork,
        IUnitOfWork<LogDbContext> logUnitOfWork)
    {
        _userRep = userRep;
        _logRep = logRep;
        _mainUnitOfWork = mainUnitOfWork;
        _logUnitOfWork = logUnitOfWork;
    }
}
```

### 条件批量更新（.NET 10+）

在批量更新时，根据条件决定是否更新特定字段。调用仓储更新时，如果所有条件都跳过，返回 0。

```csharp
// 示例1：当值不为 null 时才更新
string? email = GetUserEmailInput();
string? phone = GetUserPhoneInput();

await repository.UpdateAsync(
    x => x.Id == userId,
    x => x.SetPropertyIfNotNull(u => u.Email, email)
         .SetPropertyIfNotNull(u => u.Phone, phone)
);

// 示例2：当字符串不为空白时才更新
string? userName = GetUserNameInput();

await repository.UpdateAsync(
    x => x.Id == userId,
    x => x.SetPropertyIfNotNullOrWhiteSpace(u => u.UserName, userName)
         .SetProperty(u => u.UpdateTime, DateTime.Now) // 无条件更新
);

// 示例3：根据布尔条件决定是否更新
bool shouldActivate = CheckActivationCondition();
await repository.UpdateAsync(
    x => x.Id == userId,
    x => x.SetPropertyIfTrue(shouldActivate, u => u.IsActive, true)
         .SetPropertyIfTrue(shouldActivate, u => u.ActivationDate, DateTime.Today)
);

// 示例4：使用自定义条件
int newScore = GetScore();
await repository.UpdateAsync(
    x => x.Id == userId,
    x => x.SetPropertyIf(score => score > 0, u => u.Score, newScore)
);

// 示例5：混合使用普通 SetProperty 和条件更新
await repository.UpdateAsync(
    x => x.IsActive == false,
    x => x.SetProperty(u => u.UpdateTime, DateTime.Now) // 无条件更新
         .SetPropertyIfNotNull(u => u.LastLoginIp, userIp) // 条件更新
         .SetPropertyIfNotNullOrWhiteSpace(u => u.Comment, comment) // 条件更新
);
```

#### 条件更新方法说明

| 方法                                                  | 描述                             | 适用版本     |
|-----------------------------------------------------|--------------------------------|----------|
| `SetPropertyIfTrue(condition, property, value)`     | 当 condition 为 true 时才设置属性      | .NET 10+ |
| `SetPropertyIfNotNull(property, value)`             | 当 value 不为 null 时才设置属性（引用类型）   | .NET 10+ |
| `SetPropertyIfNotNullOrWhiteSpace(property, value)` | 当 value 不为 null 或空白时才设置属性（字符串） | .NET 10+ |
| `SetPropertyIf(condition, property, value)`         | 使用自定义条件判断是否设置属性                | .NET 10+ |

### 原生 SQL 查询

原生 SQL 使用当前事务。参数请传入对应驱动的 `DbParameter`（如 `NpgsqlParameter`），不要拼接用户输入。

```csharp
using System.Data;

public class UserRow
{
    public long Id { get; set; }
    public string Account { get; set; } = string.Empty;
}

public class SqlQueryService
{
    private readonly IUnitOfWork _unitOfWork;

    public SqlQueryService(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork;
    }

    // 执行 SQL 命令
    public async Task<int> ExecuteSqlAsync(string sql, params object[] parameters)
    {
        return await _unitOfWork.ExecuteSqlCommandAsync(sql, parameters);
    }

    // 查询标量值
    public async Task<object> ExecuteScalarAsync(string sql, params object[] parameters)
    {
        return await _unitOfWork.ExecuteScalarAsync(sql, parameters);
    }

    // SQL 查询列表
    public async Task<List<UserRow>> SqlQueryListAsync(string sql, params object[] parameters)
    {
        return await _unitOfWork.SqlQueryListAsync<UserRow>(sql, parameters);
    }

    // SQL 查询 DataTable
    public async Task<DataTable> SqlQueryDataTableAsync(string sql, params object[] parameters)
    {
        return await _unitOfWork.SqlQueryDataTableAsync(sql, parameters);
    }
}
```

### 分页查询扩展

```csharp
// 按多个字段排序并获取总条数
var request = new GetPageSortRequest(1, 20, new[]
{
    new SortContent(nameof(User.CreateTime), SortEnum.Desc),
    new SortContent(nameof(User.Id), SortEnum.Desc)
});
var page = await _userRep.GetPageListAsync(_userRep.EntitiesNoTacking, request);
var total = page.PageInfo.Total;

// 只查询当前页
var items = await _userRep.EntitiesNoTacking.OrderBy(x => x.Id).ToPageListAsync(1, 20);
```

## API 接口说明

### IBaseRepository\<TEntity>

#### 查询方法

| 方法                        | 说明                    |
|---------------------------|-----------------------|
| `GetByIdAsync(id)`        | 根据ID获取实体              |
| `GetAsync(predicate)`     | 根据条件获取单个实体            |
| `GetListAsync(predicate)` | 根据条件获取实体列表            |
| `GetPageListAsync(...)`   | 分页查询                  |
| `AnyAsync(predicate)`     | 判断是否存在符合条件的记录         |
| `CountAsync(predicate)`   | 统计符合条件的记录数            |
| `Entities`          | 获取 IQueryable 用于自定义查询 |

#### 操作方法

| 方法                                                        | 说明   |
|-----------------------------------------------------------|------|
| `AddAsync(entity, submit = false)`                   | 添加实体 |
| `AddAsync(entities, submit = false)`                 | 批量添加 |
| `UpdateAsync(entity, submit = false)`                | 更新实体 |
| `UpdateAsync(predicate, expression)` | 批量更新 |
| `DeleteAsync(entity, submit = false)`                | 删除实体 |
| `DeleteAsync(predicate)`             | 批量删除 |

实体或集合重载的 `submit` 默认为 false，此时只跟踪改动，返回 1。传 true 会保存当前上下文的全部待处理改动。条件删除和批量更新立即执行并返回影响行数。批量操作后重新调用 `GetByIdAsync` 会刷新未修改的跟踪对象。需要数据库快照时使用 `EntitiesNoTacking`。

### IUnitOfWork

| 方法                                             | 说明                    |
|------------------------------------------------|-----------------------|
| `SaveChangesAsync()`                             | 保存更改                  |
| `CommitTransactionAsync(action)`                 | 在事务中执行操作（Lambda方式）      |
| `BeginTransactionScopeAsync()`                   | 开启显式事务作用域（推荐）          |
| `GetDatabase()`                                  | 获取数据库门面               |
| `ExecuteSqlCommand(sql, parameters)`             | 执行 SQL 命令             |
| `ExecuteScalar(sql, parameters)`              | 查询标量值                  |
| `GetRepository<TEntity>()`                       | 获取指定实体的仓储              |

### ITransactionScope（事务作用域接口）

| 方法              | 说明   |
|-----------------|------|
| `CommitAsync()`  | 提交事务 |
| `RollbackAsync()` | 回滚事务 |

## 配置选项

### EfCoreConnectOption

| 选项                  | 类型     | 默认值      | 说明                   |
|---------------------|--------|----------|----------------------|
| `ConnectionString`  | string | -        | 数据库连接字符串             |
| `Schema`            | string | 未指定 | PostgreSQL Schema 名称 |
| `WorkId`            | int    | 当前进程的雪花节点编号 | 机器ID，用于分布式ID生成（0~1023） |
| `IsSnakeCaseNaming` | bool   | true     | PostgreSQL 是否使用蛇形命名 |
| `UseOldUpdateColumn` | bool | false | 使用旧的审计字段名 |

### ID 迁移兼容性

当前版本使用 `Azrng.Core.Helpers.Snowflake` 生成 ID，其时间纪元为 2018-03-15；`IdHelper 1.4.1` 使用的时间纪元为 2010-11-04 01:42:54 UTC。两者生成的历史 ID 不能按同一时间规则解析，并且在现行日期范围内存在时间戳字段重叠的可能。

如果数据库已经使用过 `IdHelper` 生成 ID，升级前请先完成历史数据盘点和碰撞评估；不要在未验证的情况下直接让新旧生成器使用相同的 WorkerId 写入同一张表。

## 常见问题

### 1. PostgreSQL 时间类型问题

审计实体配置基类在 PostgreSQL 中默认使用无时区 DateTime (`timestamp without time zone`)，以避免 PostgreSQL 时区问题。如需使用有时区的时间，可以在配置中使用
`IsTimeZoneDateTime`。

```csharp
builder.Property(x => x.CreateTime)
    .IsTimeZoneDateTime(); // 使用有时区的时间
```

### 2. 多 DbContext 时如何获取 Repository

当有多个 DbContext 时，需要指定 DbContext 类型：

```csharp
IBaseRepository<User, MainDbContext> repository
```

### 3. 如何使用追踪查询和非追踪查询

```csharp
// 追踪查询（默认）
var user1 = await _userRep.GetByIdAsync(id);

// 非追踪查询（只读场景性能更好）
var user2 = await _userRep.Entities
    .AsNoTracking()
    .FirstOrDefaultAsync(x => x.Id == id);
```

### 4. 如何处理软删除

以下示例针对继承 `IdentityOperatorStatusEntity` 的实体。该实体包含 `Deleted` 字段。

```csharp
// 软删除
await _userRep.UpdateAsync(
    x => x.Id == userId,
    x => x.SetProperty(u => u.Deleted, true)
);

// 查询时过滤已删除
var users = await _userRep.GetListAsync(x => !x.Deleted);
```

### 5. 三种事务管理方式如何选择

该库提供了三种事务管理方式，各有适用场景：

#### Lambda表达式方式（`CommitTransactionAsync`）
```csharp
await _unitOfWork.CommitTransactionAsync(async () =>
{
    // 业务逻辑
    await _unitOfWork.SaveChangesAsync();
});
```
**适用场景**：简单事务，代码量少的操作

#### 显式事务作用域（`BeginTransactionScopeAsync`）推荐
```csharp
await using var scope = await _unitOfWork.BeginTransactionScopeAsync();
try
{
    // 业务逻辑
    await _unitOfWork.SaveChangesAsync();
    await scope.CommitAsync();
}
catch
{
    await scope.RollbackAsync();
    throw;
}
```
**适用场景**：
- 需要更清晰的事务边界
- 复杂业务逻辑，代码量大
- 需要在事务前/后执行其他操作
- 便于调试和错误追踪

#### 手动管理事务
```csharp
await using var tran = await _unitOfWork.GetDatabase().BeginTransactionAsync();
try
{
    // 业务逻辑
    await _unitOfWork.SaveChangesAsync();
    await tran.CommitAsync();
}
catch
{
    await tran.RollbackAsync();
    throw;
}
```
**适用场景**：需要直接访问 EF Core 事务对象

**推荐使用显式事务作用域**，因为它提供了：
- 更清晰的代码结构（using语法）
- 自动资源管理（Dispose自动回滚未提交的事务）
- 防止重复提交/回滚的状态检查
- 完整的日志记录

## 版本更新记录

### 1.9.1

- 修复服务端 Blazor 使用默认上下文工厂时，自动审计无法获取当前会话用户的问题。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.EFCore/CHANGELOG.md)
