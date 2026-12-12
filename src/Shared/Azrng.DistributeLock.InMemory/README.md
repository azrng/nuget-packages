# Azrng.DistributeLock.InMemory

这是一个基于内存实现的分布式锁库，适用于同一个锁提供者实例内的并发控制。它是 Azrng.DistributeLock.Core 的具体实现之一。

## 功能特性

- 基于内存的分布式锁实现
- 同一依赖注入容器内共享单例锁提供者
- 支持锁的自动续期机制
- 支持可配置的锁过期时间和获取锁超时时间
- 基于 ConcurrentDictionary 实现线程安全
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 10.0

## 安装

通过 NuGet 安装:

```
Install-Package Azrng.DistributeLock.InMemory -Version 1.0.0
```

或通过 .NET CLI:

```
dotnet add package Azrng.DistributeLock.InMemory --version 1.0.0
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
// 添加内存分布式锁服务
services.AddInMemory();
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

### 参数说明

`LockAsync` 方法参数：

- `lockKey`: 分布式锁的唯一标识
- `expire`: 锁的过期时间，默认5秒
- `getLockTimeOut`: 获取锁的等待时间，默认5秒
- `autoExtend`: 是否自动延期，默认开启

## 实现原理

内存分布式锁基于 `ConcurrentDictionary` 实现，适用于单进程内的同步。当多个线程尝试获取同一个锁时：

1. 第一个请求会成功获取锁，键值对（锁值 + 过期时间）会被添加到字典中
2. 后续请求会进入等待状态，直到锁被释放、过期或等待超时
3. 锁会在 await using 语句结束时自动释放，从字典中移除对应键值对
4. 锁支持过期：持有者未释放且未续期时，过期后可被其他请求接管；释放和续期都会校验锁值，不会误操作他人持有的锁（与 Redis / PostgreSQL 实现语义一致）

## 适用场景

- 单机部署的应用程序
- 使用同一提供者的多线程任务
- 测试环境或开发环境
- 不需要跨机器协调的简单场景

## 注意事项

1. 该实现不适用于真正的分布式环境（多台机器）
2. 应用程序重启会导致所有锁丢失
3. 每个提供者实例有独立字典。不同容器、不同进程之间需要使用 Redis 或 PostgreSQL 协调

## 版本更新记录

* 1.0.0
  * 同一服务集合重复注册时保留第一个锁提供者。零等待只尝试一次，过期锁可被原子接管。即使没有后续请求，也会定期回收过期键。
  * 依赖 Core 1.0.0。自动续期要求租期至少 100 毫秒，释放失败会抛出异常。

* 0.4.0
  * 实现真实的过期语义：锁过期后可被接管，续期和释放校验锁值，与 Redis / PostgreSQL 行为对齐
  * 默认过期时间由 30 秒调整为 5 秒，与接口文档及其他实现保持一致
  * 跟随 Core 0.4.0：`LockAsync` 返回 `LockInstance?`，支持 `LockLostToken`
* 0.3.0
  * 更新延期代码
* 0.2.0
  * 更新README.md
* 0.1.1
  * 纠正版本问题
* 0.1.0
  * 支持.Net10
* 0.0.1
  * 基础示例发版