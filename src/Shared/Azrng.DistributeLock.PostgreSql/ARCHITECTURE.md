# Azrng.DistributeLock.PostgreSql 架构设计文档

## 项目概述

`Azrng.DistributeLock.PostgreSql` 是一个基于 PostgreSQL 数据库实现的分布式锁库，专为真正的分布式环境设计。该项目遵循提供者模式（Provider Pattern），通过实现 `Azrng.DistributeLock.Core` 中定义的核心接口来提供 PostgreSQL 特定的分布式锁实现。

## 整体架构

### 架构分层

```
┌─────────────────────────────────────────────────────────┐
│                   应用层 (Application)                    │
│           services.AddDbLockProvider(...)               │
└─────────────────────┬───────────────────────────────────┘
                      │
┌─────────────────────▼───────────────────────────────────┐
│              接口抽象层 (Core Abstraction)                │
│                 ILockProvider                            │
│           Task<LockInstance?>     LockAsync(...)         │
└─────────────────────┬───────────────────────────────────┘
                      │
┌─────────────────────▼───────────────────────────────────┐
│              实现层 (PostgreSql Implementation)            │
│                  DbLockProvider                          │
│                 (单例, Singleton)                        │
└─────────────────────┬───────────────────────────────────┘
                      │
┌─────────────────────▼───────────────────────────────────┐
│             数据源提供层 (Data Source Layer)              │
│           DbLockDataSourceProvider                       │
│          实现 ILockDataSourceProvider 接口               │
└─────────────────────┬───────────────────────────────────┘
                      │
┌─────────────────────▼───────────────────────────────────┐
│              锁实例层 (Lock Instance)                     │
│                 LockInstance                             │
│           实现 IAsyncDisposable 接口                     │
└─────────────────────┬───────────────────────────────────┘
                      │
┌─────────────────────▼───────────────────────────────────┐
│           PostgreSQL 数据库 (Database Layer)              │
│      {schema}.{table} (默认: public.distribute_lock)      │
└─────────────────────────────────────────────────────────┘
```

### 核心组件

`AddDbLockProvider` 注册单例 `DbLockProvider` 和 `DbLockOptions`。首次解析提供者会校验表名、模式名并初始化锁表。每次取锁创建新的锁值和 `LockInstance`。锁操作独立于业务事务，连接不自动加入 `TransactionScope`。

## 核心设计原理

### 1. 数据库表结构

```sql
CREATE SCHEMA IF NOT EXISTS {schema};
CREATE TABLE IF NOT EXISTS {schema}.{table} (
    key TEXT NOT NULL CONSTRAINT {table}_pk PRIMARY KEY,
    value TEXT NOT NULL,
    expire_time TIMESTAMP WITHOUT TIME ZONE NOT NULL
);
```

**字段说明**：
- `key`: 锁的唯一标识（主键）
- `value`: 锁持有者标识（GUID），用于验证释放权限
- `expire_time`: 锁过期时间，用于自动清理失效锁

### 2. 加锁机制

每次尝试单独打开连接，以 `INSERT ... ON CONFLICT (key) DO UPDATE ... WHERE` 写入新锁或接管过期锁。只有当前行已经过期才允许覆盖。更新和过期判断均使用数据库的 UTC 时间。

连接等待、执行命令与重试都消耗取锁预算。每次尝试归还连接后才等待下一轮，避免让等待者占住续期和释放所需的连接。零等待执行一次 SQL，设置很短的数据库锁等待上限。超时或租期已经耗尽的成功结果不会交给调用方，后台按原锁值补偿释放。

### 3. 解锁机制

```
DELETE FROM {table}
WHERE key = @lockKey AND value = @lockValue
```

**关键点**：
- 只删除匹配 `lockKey` 和 `lockValue` 的记录
- 防止误删其他客户端持有的锁
- 释放后每个提供者最多每 5 分钟回收一批过期行，单批最多 100 条。使用 `FOR UPDATE SKIP LOCKED` 跳过正在处理的行。

### 4. 续期与释放

续期在同一条 SQL 中先用 `SELECT ... FOR UPDATE` 锁定匹配键和持有者值的行，再由外层 `UPDATE` 按数据库当前时间核对有效期。即使续期命令在客户端等待超时后才获得行锁，也不能延长已过期的租约。释放操作可重复执行，数据库错误由调用方处理。

## 安全特性

### 1. SQL 注入防护

**标识符验证** [DbLockDataSourceProvider.cs](DbLockDataSourceProvider.cs)

```csharp
private static bool IsValidIdentifier(string identifier)
{
    if (string.IsNullOrWhiteSpace(identifier)) return false;
    if (identifier.Length > 63) return false;
    return identifier.All(c => char.IsLetterOrDigit(c) || c == '_')
           && !char.IsDigit(identifier[0]);
}
```

**参数化查询**：
- 所有用户输入都使用 `@parameter` 参数化形式
- schema 和 table 名称在初始化时进行严格验证

### 2. 时区处理

使用 `clock_timestamp() AT TIME ZONE 'utc'` 取得实际数据库时间。库内使用无时区时间戳表示 UTC，应用服务器的本地时区不参与计算。

## 并发控制

### 1. 重试机制

- **重试间隔**：10ms
- **最大重试时间**：由 `getLockTimeOut` 参数控制（默认5秒）
- **退避策略**：固定间隔重试

### 2. 线程安全

同一个实例的取锁和释放串行执行，独立调用方由数据库主键和条件更新协调。

## 自动续期详解

自动续期要求租期至少 100 毫秒。正常间隔为租期的三分之一，最长 10 秒。`LockInstance` 记录最近一次成功操作开始的单调计时，以保证操作耗时计入租期。

- 明确失去所有权时立即取消 `LockLostToken`。续期抛出临时异常时只在剩余租期内重试，连续 3 次异常或租期内未确认成功即通知业务。
- 业务需要主动响应 `LockLostToken`。自动续期不能阻止进程暂停后旧任务继续写入。
- 等待续期时只弱引用锁实例。使用 `await using` 确定释放时机，释放时先停止续期，再按锁值解锁。底层释放异常会传递给调用方。

## 使用流程图

```
应用程序
   │
   │ services.AddDbLockProvider(...)
   ↓
DbLockProvider (单例)
   │
   │ LockAsync("my_key")
   ↓
LockInstance (创建)
   │
   ├─→ [加锁] ─→ AcquireAsync()
   │                │
   │                ├─→ 成功 ─→ 启动自动续期任务
   │                │
   │                └─→ 失败/超时 ─→ 返回 null
   │
   ├─→ [使用锁] ─→ 执行临界区代码
   │
   └─→ [释放锁] ─→ DisposeAsync()
                     │
                     ├─→ 取消续期任务
                     ├─→ ReleaseLockAsync()
                     └─→ 返回
```

## 性能考虑

### 优点

1. **强一致性**：基于 ACID 事务保证
2. **持久化**：锁状态持久化到数据库
3. **可靠性**：即使应用程序崩溃，锁也会自动过期

### 缺点

1. **性能限制**：
   - 每次加锁/解锁需要数据库往返
   - 高并发下可能成为瓶颈
   - 续期操作增加数据库负载

2. **网络依赖**：依赖数据库连接稳定性

### 适用场景

✅ **适合**：
- 真正的多机器分布式环境
- 需要持久化锁状态的场景
- 中低并发场景（< 1000 TPS）
- 对一致性要求高于性能的场景

❌ **不适合**：
- 只需同一个提供者实例内互斥的场景可选内存锁
- 超高并发场景（建议使用 Redis）
- 对性能要求极高的场景

## 依赖关系

```
Azrng.DistributeLock.PostgreSql
    ↓ 依赖
Azrng.DistributeLock.Core (接口定义)
    ↓ 依赖
Microsoft.Extensions.DependencyInjection (DI)
Microsoft.Extensions.Logging.Abstractions (日志)
Microsoft.Extensions.Options (选项模式)
Dapper (ORM)
Npgsql (PostgreSQL 驱动)
```

## 多目标框架

项目支持以下 .NET 版本：
- .NET 6.0
- .NET 7.0
- .NET 8.0
- .NET 10.0

## 最佳实践

按业务资源生成稳定的锁键，缩短临界区，并按固定顺序获取多把锁。长任务应在锁丢失时尽快停止。

```csharp
await using var handle = await provider.LockAsync($"order:{orderId}");
if (handle is null)
    return;

await ProcessOrderAsync(orderId, handle.LockLostToken);
```

## 监控与日志

关注初始化异常、续期失败、锁丢失、补偿释放失败和过期记录清理异常。业务应记录释放异常并避免输出锁值。

## 版本历史

- **0.2.0**: 更新 README.md
- **0.1.1**: 正式版发布，修正版本问题
- **0.1.0**: 支持 .NET 10
- **0.0.1**: 基础版本发布

## 参考资料

- [PostgreSQL INSERT...ON CONFLICT](https://www.postgresql.org/docs/current/sql-insert.html#SQL-ON-CONFLICT)
- [Dapper ORM](https://github.com/DapperLib/Dapper)
- [Npgsql Documentation](https://www.npgsql.org/docs/)