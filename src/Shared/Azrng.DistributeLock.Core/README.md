# Azrng.DistributeLock.Core

这是一个分布式锁核心库，提供了分布式锁的基础接口和实现，可用于构建基于不同数据存储的分布式锁解决方案。

## 功能特性

- 抽象的分布式锁接口设计
- 支持自动续期机制
- 支持锁丢失通知（无法确认继续持有锁时通过 `LockLostToken` 通知业务）
- 支持可配置的锁过期时间和获取锁超时时间
- 基于异步 disposable 模式的安全资源释放
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 10.0
- 内置锁实例管理和异常处理

## 安装

通过 NuGet 安装:

```
Install-Package Azrng.DistributeLock.Core -Version 1.0.0
```

或通过 .NET CLI:

```
dotnet add package Azrng.DistributeLock.Core --version 1.0.0
```

## 取锁和释放

- 取锁默认最多等待 5 秒。等待时间大于零时，首次请求和重试共用这段时间，超时返回 `null`。`TimeSpan.Zero` 表示只尝试一次，仍需等待这一次操作的结果。
- 自动续期默认开启，租期至少 100 毫秒。需要更短的租期时显式传入 `autoExtend: false`，并确保业务在租期内完成。
- 自动续期时把 `LockLostToken` 传给支持取消的业务。确认所有权丢失后立即取消令牌。暂时异常仅在已确认租期内重试，连续 3 次异常或租期耗尽时停止续期并通知业务。
- 使用 `await using` 释放锁。一个实例只能成功获取一次，重复释放安全。底层释放失败会向调用方抛出异常。不要依赖垃圾回收释放锁。
- 每个服务集合只注册一种锁实现，重复调用内置注册方法保留首次注册的提供者和配置。

## 核心概念

### ILockProvider

`ILockProvider` 是分布式锁的主要接口，提供了 `LockAsync` 方法用于获取分布式锁。

参数说明：
- `lockKey`: 分布式锁的唯一标识
- `expire`: 锁的过期时间，默认5秒
- `getLockTimeOut`: 获取锁的等待时间，默认5秒
- `autoExtend`: 是否自动延期，默认开启

### ILockDataSourceProvider

`ILockDataSourceProvider` 是数据源提供程序接口，定义了分布式锁底层操作：
- `TakeLockAsync` 获取锁
- `ExtendLockAsync` 延长锁
- `ReleaseLockAsync` 释放锁

### LockInstance

`LockInstance` 是锁的实例实现，实现了 `IAsyncDisposable` 接口，通过 await using 语句可以自动释放锁资源。

`LockAsync` 直接返回 `LockInstance?`，可以访问以下成员：
- `LockLostToken` 在自动续期确认丢锁或无法及时确认所有权时取消。
- `ExtendFailureCount`: 当前连续续期失败次数
- `IsDisposed` / `LockKey` / `ExpireTime` / `IsAutoExtendEnabled`

```csharp
await using var lockInstance = await _lockProvider.LockAsync("my_lock_key");
if (lockInstance != null)
{
    // 把 LockLostToken 传给业务逻辑，锁丢失时及时中止
    await DoLongRunningWorkAsync(lockInstance.LockLostToken);
}
```

## 使用方法

### 基本使用

```csharp
// 获取分布式锁
await using var lockInstance = await _lockProvider.LockAsync("my_lock_key");

if (lockInstance != null)
{
    // 成功获取锁，执行临界区代码
    // 锁会在 await using 语句结束时自动释放
    DoCriticalWork();
}
else
{
    // 获取锁失败
    Console.WriteLine("无法获取分布式锁");
}
```

### 带自定义参数的使用

```csharp
// 获取分布式锁，设置过期时间和等待时间
await using var lockInstance = await _lockProvider.LockAsync(
    "my_lock_key",
    expire: TimeSpan.FromSeconds(10),
    getLockTimeOut: TimeSpan.FromSeconds(3),
    autoExtend: true);

if (lockInstance != null)
{
    // 成功获取锁，执行临界区代码
    DoCriticalWork();
}
```

## 实现示例

* 内存锁：Azrng.DistributeLock.InMemory
* Redis分布式锁：Azrng.DistributeLock.Redis
* pg数据库分布式锁：Azrng.DistributeLock.PostgreSql

## 版本更新记录

* 1.0.0
  * 自动续期要求租期至少 100 毫秒。确认丢锁时立即取消 `LockLostToken`，临时异常仅在剩余租期内重试。
  * 已持有或已释放的实例不能再次取锁。`DisposeAsync` 会将释放异常传递给调用方。

* 0.4.0
  * `LockAsync` 返回类型由 `IAsyncDisposable?` 调整为 `LockInstance?`（`await using` 用法不受影响；将返回值赋给 `Task<IAsyncDisposable?>` 委托时需改为 `async/await` 包装）
  * 新增 `LockLostToken`：续期连续失败导致锁可能丢失时通知业务
  * 移除终结器：终结器在 finalizer 线程同步阻塞异步且并不真正释放锁，存在误导；未释放的锁交由各实现的过期机制回收
  * 续期间隔下限由 1 秒调整为 100 毫秒，避免短过期时间的锁在首次续期前就过期
  * `LockAsync` 对非法的 `expire` / `getLockTimeOut` 参数抛出异常
* 0.2.0
  * 更新LockInstance
* 0.1.1
  * 纠正版本问题
* 0.1.0
  * 支持.Net10
* 0.0.1
  * 基础示例发版