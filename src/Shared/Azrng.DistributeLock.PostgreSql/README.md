# Azrng.DistributeLock.PostgreSql

这是一个基于 PostgreSQL 实现的分布式锁库，适用于真正的分布式环境。它是 Azrng.DistributeLock.Core 的具体实现之一。

## 功能特性

- 基于 PostgreSQL 数据库的分布式锁实现
- 适用于多台机器部署的真正分布式环境
- 支持锁的自动续期机制
- 支持可配置的锁过期时间和获取锁超时时间
- 自动创建所需的数据库表和模式
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 10.0

## 安装

通过 NuGet 安装:

```
Install-Package Azrng.DistributeLock.PostgreSql -Version 1.0.0
```

或通过 .NET CLI:

```
dotnet add package Azrng.DistributeLock.PostgreSql --version 1.0.0
```

## 取锁和释放

- 取锁默认最多等待 5 秒。等待时间大于零时，首次请求和重试共用这段时间，超时返回 `null`。`TimeSpan.Zero` 表示只尝试一次，仍需等待这一次操作的结果。
- 自动续期默认开启，租期至少 100 毫秒。需要更短的租期时显式传入 `autoExtend: false`，并确保业务在租期内完成。
- 自动续期时把 `LockLostToken` 传给支持取消的业务。确认所有权丢失后立即取消令牌。暂时异常仅在已确认租期内重试，连续 3 次异常或租期耗尽时停止续期并通知业务。
- 使用 `await using` 释放锁。一个实例只能成功获取一次，重复释放安全。底层释放失败会向调用方抛出异常。不要依赖垃圾回收释放锁。
- 每个服务集合只注册一种锁实现，重复调用内置注册方法保留首次注册的提供者和配置。

## 使用方法

### 注册服务

在 Program.cs 中注册服务：

```csharp
// 添加 PostgreSQL 分布式锁服务
services.AddDbLockProvider(
    connectionString: "Host=localhost;Port=5432;Database=mydb;Username=user;Password=password",
    schema: "locks",  // 可选，默认为 "public"
    table: "distributed_locks"  // 可选，默认为 "distribute_lock"
);
```

### 在服务中使用

注入 `ILockProvider` 接口并在代码中使用：

```csharp
public class MyService
{
    private readonly ILockProvider _lockProvider;

    public MyService(ILockProvider lockProvider)
    {
        _lockProvider = lockProvider;
    }

    public async Task DoWorkAsync()
    {
        // 获取分布式锁
        await using var lockInstance = await _lockProvider.LockAsync("my_lock_key");

        if (lockInstance != null)
        {
            // 成功获取锁，执行临界区代码
            // 锁会在 await using 语句结束时自动释放
            await DoCriticalWorkAsync();
        }
        else
        {
            // 获取锁失败
            Console.WriteLine("无法获取分布式锁");
        }
    }

    public async Task DoWorkWithCustomParamsAsync()
    {
        // 获取分布式锁，设置过期时间和等待时间
        await using var lockInstance = await _lockProvider.LockAsync(
            "my_lock_key",
            expire: TimeSpan.FromSeconds(10),
            getLockTimeOut: TimeSpan.FromSeconds(3),
            autoExtend: true);

        if (lockInstance != null)
        {
            // 成功获取锁，执行临界区代码
            await DoCriticalWorkAsync();
        }
    }
}
```

### 配置选项

`DbLockOptions` 类提供了以下配置选项：

- `ConnectionString`: PostgreSQL 数据库连接字符串
- `Schema`: 锁表所在的数据库模式，默认为 "public"
- `Table`: 锁表的名称，默认为 "distribute_lock"
- `DefaultExpireTime`: 默认的锁过期时间，默认为 5 秒

### 参数说明

`LockAsync` 方法参数：

- `lockKey`: 分布式锁的唯一标识
- `expire`: 锁的过期时间，默认使用配置中的 DefaultExpireTime
- `getLockTimeOut`: 获取锁的等待时间，默认5秒
- `autoExtend`: 是否自动延期，默认开启

## 实现原理

PostgreSQL 分布式锁基于数据库表实现，通过以下方式保证分布式锁的正确性：

1. 用 `INSERT ... ON CONFLICT DO UPDATE ... WHERE` 在一条 SQL 内插入或接管已过期的锁。时间以数据库 `clock_timestamp() AT TIME ZONE 'utc'` 为准。
2. 每次尝试后归还连接，锁操作独立于业务事务。打开连接计入等待时间，发送加锁命令时开始估算有效租期。
3. 续期要求锁值匹配且锁未过期。释放按键和锁值匹配，释放后每个提供者最多每 5 分钟顺带清理一批过期记录，每批最多 100 条。

创建的表结构如下：

```sql
CREATE TABLE distribute_lock (
    key TEXT NOT NULL PRIMARY KEY,
    value TEXT NOT NULL,
    expire_time TIMESTAMP WITHOUT TIME ZONE NOT NULL
);
```

## 适用场景

- 多台机器部署的分布式应用
- 需要跨进程、跨机器协调的场景
- 生产环境的分布式锁需求
- 需要持久化锁状态的场景

## 注意事项

1. 需要确保数据库连接字符串正确配置
2. 确保应用程序有足够的数据库权限创建表和模式
3. 在高并发场景下，性能可能不如 Redis 等内存数据库

## 集成测试

运行 `Azrng.DistributeLock.Pgsql.Test` 前，用进程环境变量 `AZRNG_LOCK_PG_CONN` 指定独立测试实例的连接字符串。测试会写入和删除测试锁。未设置时跳过集成测试，注册校验仍会执行。

## 版本更新记录

* 1.0.0
  * 取锁重试间归还连接，原子接管过期锁，避免返回已经过期的租约。续期在取得行锁后复查有效期，防止延长已过期的锁。锁操作独立于业务事务。
  * 重复注册保留首次配置。依赖 Core 1.0.0，自动续期要求租期至少 100 毫秒，释放失败会抛出异常。

* 0.3.0
  * 过期判断改用数据库时钟（原实现使用客户端硬编码 UTC+8 时间，多机时钟偏移会影响锁正确性；升级后存量未过期锁的 expire_time 若为东八区时间，短时间内可能被视为未过期，锁本身生命周期短，影响一般可忽略）
  * 升级 Npgsql 至含 CVE-2024-32655 修复的版本（6.0.11 / 7.0.7 / 8.0.5）
  * 注册时校验连接字符串、schema、table 参数
  * 初始化失败日志不再输出连接字符串，避免泄漏密码
  * 跟随 Core 0.4.0：`LockAsync` 返回 `LockInstance?`，支持 `LockLostToken` 锁丢失通知
* 0.2.0
  * 更新README.md
* 0.1.1
  * pgsql包更新正式版
  * 纠正版本问题
* 0.1.0
  * 支持.Net10
* 0.0.1
  * 基础示例发版