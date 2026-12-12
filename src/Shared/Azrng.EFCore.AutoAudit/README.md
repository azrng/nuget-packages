# Azrng.EFCore.AutoAudit

一个基于 EF Core 的自动审计包，用于自动记录数据库操作的审计日志。

## 功能特性

- **自动审计**: 自动记录 INSERT、UPDATE、DELETE 操作的变更
- **敏感属性过滤**: 自动过滤敏感字段（如 Password、Token、Secret 等）
- **灵活的存储方式**: 支持数据库存储、文件存储，可自定义存储实现
- **可配置过滤**: 支持实体级别和属性级别的过滤
- **用户追踪**: 支持自定义用户 ID 提供者
- **多数据库支持**: 支持 PostgreSQL、MySQL、SQLite 等多种数据库

## 安装

```bash
dotnet add package Azrng.EFCore.AutoAudit --version 1.0.1-beta2
```

包支持 .NET 8 和 9。请为业务和审计上下文安装对应 EF Core 版本的数据库驱动。

## 前置准备

### 创建审计表

使用 `WithAuditRecordsDbContextStore` 时，ASP.NET Core 宿主启动阶段会尝试建表，需要相应权限。控制台等没有启动过滤器的宿主应自行初始化审计表。以下为 PostgreSQL 的表结构。

```sql
CREATE TABLE public.audit_record
(
    id             varchar(50)              NOT NULL
        CONSTRAINT audit_record_pk
            PRIMARY KEY,
    table_name     varchar(120),
    operation_type integer,
    object_id      text,
    origin_value   text,
    new_value      text,
    extra          text,
    updater        text,
    update_time    timestamp with time zone NOT NULL,
    is_success      boolean                  NOT NULL
);

COMMENT ON TABLE public.audit_record IS '审计记录表';

COMMENT ON COLUMN public.audit_record.table_name IS '表名';

COMMENT ON COLUMN public.audit_record.operation_type IS '操作类型：0查询，1添加，2修改，3删除';

COMMENT ON COLUMN public.audit_record.origin_value IS '修改前的值';

COMMENT ON COLUMN public.audit_record.new_value IS '修改后的值';

COMMENT ON COLUMN public.audit_record.extra IS '扩展信息';

COMMENT ON COLUMN public.audit_record.updater IS '操作人';

COMMENT ON COLUMN public.audit_record.update_time IS '操作时间';

COMMENT ON COLUMN public.audit_record.is_success IS '是否成功';
```

其他数据库请参考上述结构创建相应表。

## 快速开始

### 基础配置

```csharp
using Azrng.Core.Model;
using Azrng.EFCore.AutoAudit;
using Microsoft.EntityFrameworkCore;

// 1. 在业务上下文挂载审计拦截器
builder.Services.AddDbContext<OpenDbContext>((provider, options) =>
{
    options.UseNpgsql(conn);
    options.AddAuditInterceptor(provider);
});

// 2. 添加审计服务
builder.Services.AddEFCoreAutoAudit(config =>
{
    config.WithAuditRecordsDbContextStore(options =>
    {
        options.UseNpgsql(conn);
    });
}, DatabaseType.PostgresSql);
```

### 服务端 Blazor 与上下文工厂

在上面的第一步中，使用工厂时改用以下注册。第二步的存储配置保持不变。每次操作独立创建并释放上下文。

```csharp
builder.Services.AddDbContextFactory<OpenDbContext>((provider, options) =>
{
    options.UseNpgsql(conn);
    options.AddAuditInterceptor(provider);
}, ServiceLifetime.Scoped);
```

直接注入 `IDbContextFactory<OpenDbContext>` 且用户身份依赖当前会话时，使用上面的作用域工厂。每次操作调用 `CreateDbContextAsync()` 并用 `await using` 释放。

使用 `Common.EFCore.PostgresSql` 的宿主也可以保留默认单例上下文工厂。请将 `Common.EFCore` 直接引用升级到 1.9.1 或更高版本，再注册 Blazor 工作单元工厂。

```csharp
using Azrng.EFCore;

builder.Services.AddEntityFrameworkFactory<OpenDbContext>(
    o => o.ConnectionString = conn,
    dbContextOptionBuild: (sp, options) => options.AddAuditInterceptor(sp))
    .AddBlazorUnitOfWork<OpenDbContext>();
```

组件注入 `IUnitOfWorkFactory<OpenDbContext>`，每次操作执行 `await using var work = await factory.CreateAsync();`。使用支持键控服务的依赖注入容器时，审计从创建工作单元的会话解析 `IUserIdProvider`，存储仍使用独立作用域。直接调用单例 `IDbContextFactory<T>` 无法传递会话。

普通请求沿用请求作用域。用户身份在业务保存前解析，解析异常会阻止本次写入。

### 事务与写入时机

- 拦截器只处理经过 EF Core `SaveChanges` 和 `SaveChangesAsync` 的变更。直接 SQL、`ExecuteUpdate` 和 `ExecuteDelete` 不经过该拦截器。
- 需要原子提交时，在业务上下文上显式开启并通过 EF Core 提交事务。业务库和审计库使用相同提供程序并复用同一连接，或使用完全相同的连接字符串（SQLite 内存库除外）时，数据库审计加入业务事务。审计写入失败时，调用方应回滚事务。
- 文件、自定义存储和其他数据库在收到 EF Core 提交事件后写入。显式回滚会放弃待写记录。不要在 EF Core 外部直接提交底层事务。该机制不提供跨库原子性或崩溃恢复。
- 回滚到 EF 保存点会丢弃该保存点后的延迟记录。建议只保留一个手动保存点。EF Core 8 和 9 的回调不含保存点名称。若多个活动保存点对应不同的待写记录数，回滚目标无法确定，提交前会抛出 `InvalidOperationException`，请回滚整个事务。
- 对支持 `TransactionScope` 且业务连接已加入环境事务的关系数据库，审计在环境事务提交后通过新作用域写入，回滚不写入。此时存储异常通过 `ILogger` 记录。需要同库原子提交时请使用上面的显式 EF 事务。
- 没有事务时，在业务保存成功后写入审计。立即写入或提交后写入的存储失败时，仍会尝试其余存储。单个错误原样抛出，多个错误合并为 `AggregateException`。环境事务按上一条处理。业务可能已经提交，请先确认业务结果再重试。
- 关系数据库会检查本次保存是否生成了写入命令，防止后续拦截器取消保存却返回成功行数。非关系数据库请将会抑制保存的拦截器注册在审计之前。

### 使用不同的数据库

#### MySQL

```csharp
builder.Services.AddEFCoreAutoAudit(config =>
{
    config.WithAuditRecordsDbContextStore(options =>
    {
        options.UseMySql(conn, ServerVersion.AutoDetect(conn));
    });
}, DatabaseType.MySql);
```

#### SQLite

```csharp
builder.Services.AddEFCoreAutoAudit(config =>
{
    config.WithAuditRecordsDbContextStore(options =>
    {
        options.UseSqlite("Data Source=audit.db");
    });
}, DatabaseType.Sqlite);
```

## 高级配置

### 自定义用户 ID 提供者

```csharp
// 在普通 HTTP 请求中读取用户信息
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUserIdProvider, CustomUserIdProvider>();
builder.Services.AddEFCoreAutoAudit(config =>
{
    config.WithUserIdProvider(sp => sp.GetRequiredService<IUserIdProvider>())
          .WithAuditRecordsDbContextStore(options => options.UseNpgsql(conn));
}, DatabaseType.PostgresSql);

public class CustomUserIdProvider(IHttpContextAccessor accessor) : IUserIdProvider
{
    public string? GetUserId()
    {
        // 从当前上下文获取用户 ID
        return accessor.HttpContext?.User?.FindFirst("sub")?.Value;
    }
}
```

### 忽略指定实体或表

```csharp
builder.Services.AddEFCoreAutoAudit(config =>
{
    // 方式一：通过实体类型过滤
    config.IgnoreEntity<Test2Entity>();

    // 方式二：通过表名过滤
    config.IgnoreTable("test2")
          .WithAuditRecordsDbContextStore(options => options.UseNpgsql(conn));
}, DatabaseType.PostgresSql);
```

### 使用属性过滤器

```csharp
builder.Services.AddEFCoreAutoAudit(config =>
{
    // 只审计指定的属性
    config.WithPropertyFilter((entity, property) =>
            property.Metadata.Name == "Name" ||
            property.Metadata.Name == "Email")
          .WithAuditRecordsDbContextStore(options => options.UseNpgsql(conn));
}, DatabaseType.PostgresSql);
```

### 使用自定义存储

```csharp
// 实现 IAuditStore 接口
public class CustomAuditStore : IAuditStore
{
    public async Task SaveAsync(ICollection<AuditEntryDto> auditEntries)
    {
        // 自定义存储逻辑，例如写入 Elasticsearch、发送到消息队列等
        await WriteToCustomDestination(auditEntries);
    }
}

// 注册自定义存储
builder.Services.AddEFCoreAutoAudit(config =>
{
    config.WithStore(new CustomAuditStore());
}, DatabaseType.PostgresSql);
```

### 使用文件存储

文件存储向当前工作目录的 `audits.log` 追加记录，每个批次为一行 JSON 数组。宿主需要写入权限。仅注册文件或自定义存储时无需审计数据库。

```csharp
builder.Services.AddEFCoreAutoAudit(config =>
{
    config.WithStore<AuditFileStore>();
}, DatabaseType.PostgresSql);
```

### 保存未修改的属性

```csharp
builder.Services.AddEFCoreAutoAudit(config =>
{
    // 默认只记录修改的属性，开启后记录所有属性
    config.WithUnmodifiedProperty(true)
          .WithAuditRecordsDbContextStore(options => options.UseNpgsql(conn));
}, DatabaseType.PostgresSql);
```

## 敏感属性过滤

内置过滤同时检查实体属性名和列名，忽略大小写与下划线。以下名称匹配后不会写入原值、新值或主键。对于业务特有字段，请额外设置 `IgnoreProperty<TEntity>`、`IgnoreColumn` 或白名单过滤器。升级不会清理旧记录。

各服务容器的过滤器和用户解析器相互独立。兼容接口 `AuditConfig.DisableAudit()` 和 `EnableAudit()` 仍是进程级开关。

- `Password`、`PasswordHash`、`Token`、`Secret`
- `Key`、`ApiKey`、`AccessToken`
- `RefreshToken`、`PrivateKey`、`PublicKey`
- `CreditCard`、`SSN`、`SocialSecurityNumber`
- `Pin`、`Otp`、`VerificationCode`

复杂属性在保存时生成独立快照。嵌套对象、字典以及 JSON 对象或数组文本中的同名字段也会被过滤。无法反序列化回原类型的复杂值会以过滤后的 `JsonElement` 传递给自定义存储。自由文本和编码后的内容请按业务需要排除整个属性。

## 操作类型枚举

```csharp
public enum DataOperationType
{
    Query = 0,   // 查询
    Add = 1,     // 添加
    Update = 2,  // 修改
    Delete = 3   // 删除
}
```

## API 参考

### IAuditConfigBuilder

| 方法 | 说明 |
|------|------|
| `WithUserIdProvider(IUserIdProvider)` | 设置用户 ID 提供者 |
| `WithUserIdProvider(Func<IServiceProvider, IUserIdProvider>)` | 使用工厂方法设置用户 ID 提供者 |
| `WithUnmodifiedProperty(bool)` | 是否保存未修改的属性 |
| `WithStore(IAuditStore)` | 设置审计存储服务 |
| `WithStore<TStore>()` | 设置泛型审计存储服务 |
| `WithEntityFilter(Func<EntityEntry, bool>)` | 添加实体过滤器 |
| `WithPropertyFilter(Func<EntityEntry, PropertyEntry, bool>)` | 添加属性过滤器 |

## 实库测试

将测试进程的 `AZRNG_AUTOAUDIT_PG_CONNECTION` 指向可建表的独立 PostgreSQL 测试库。测试会创建并写入 `public.audit_record`，未配置连接串时仅跳过实库用例。

## 版本历史

### 1.0.1-beta2

- 修复保存点和环境事务回滚后的误记、可变属性快照、代理实体排除及嵌套敏感字段过滤。
- 修复 Blazor 工作单元的会话身份解析。关系数据库抑制保存时不再误记，外部存储失败后继续尝试其余存储。

### 1.0.1-beta1

- 修复敏感字段过滤、临时主键回填、作用域与多上下文隔离、事务回滚和存储启动问题。支持在默认上下文工厂中挂载审计拦截器。


### 1.0.0
- EFCore 自动审计包初始版本
- 支持 INSERT、UPDATE、DELETE 操作审计
- 支持多数据库存储
- 内置敏感属性过滤
- 支持实体和属性级别过滤
### 1.0.0-beta1
- EFCore自动审计包