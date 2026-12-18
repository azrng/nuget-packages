# Common.Cache.MemoryCache

`Common.Cache.MemoryCache` 是一个基于 `Microsoft.Extensions.Caching.Memory` 的轻量封装，提供统一的缓存读写、批量删除和按模式删除能力。

## 功能特性

- 基于 ASP.NET Core `IMemoryCache`
- 支持字符串、对象、集合等多种缓存值
- 支持 `GetOrCreateAsync`
- 支持批量删除和按通配符删除
- 支持获取当前由 Provider 管理的全部缓存键
- 支持 .NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0

## 安装

```powershell
Install-Package Common.Cache.MemoryCache
```

或：

```bash
dotnet add package Common.Cache.MemoryCache --version 3.1.1
```

## 服务注册

推荐使用 `AddMemoryCacheStore`：

```csharp
services.AddMemoryCacheStore(options =>
{
    options.DefaultExpiry = TimeSpan.FromSeconds(30);
    options.CacheEmptyCollections = false;
    options.FailThrowException = true; // 缓存操作失败时是否抛出异常（默认为true）
});
```

旧方法 `AddMemoryCacheExtension` 已标记为过时，但仍可继续使用：

```csharp
services.AddMemoryCacheExtension(options =>
{
    options.DefaultExpiry = TimeSpan.FromSeconds(30);
    options.CacheEmptyCollections = false;
    options.FailThrowException = true; // 缓存操作失败时是否抛出异常（默认为true）
});
```

## 基本使用

```csharp
public class MyService
{
    private readonly ICacheProvider _cacheProvider;

    public MyService(ICacheProvider cacheProvider)
    {
        _cacheProvider = cacheProvider;
    }

    public async Task<UserInfo> GetUserAsync(string userId)
    {
        return await _cacheProvider.GetOrCreateAsync(
            $"user:{userId}",
            async () => await LoadUserFromDatabase(userId),
            TimeSpan.FromMinutes(10));
    }
}
```

### 读写缓存

```csharp
await _cacheProvider.SetAsync("name", "azrng", TimeSpan.FromMinutes(5));

var name = await _cacheProvider.GetAsync("name");
var count = await _cacheProvider.GetAsync<int>("count");
var user = await _cacheProvider.GetAsync<UserInfo>("user:1");
```

### GetOrCreateAsync

```csharp
var count = await _cacheProvider.GetOrCreateAsync(
    "counter",
    () => 0,
    TimeSpan.FromMinutes(1));
```

```csharp
var user = await _cacheProvider.GetOrCreateAsync(
    "user:1",
    async () => await LoadUserFromDatabase("1"),
    TimeSpan.FromMinutes(10));
```

### 原子计数器

`IncrementAsync` / `DecrementAsync` 提供进程内原子计数（内部基于 `Interlocked`），与 `Common.Cache.Redis` 的同名方法共享 `ICacheProvider` 契约，业务代码可在两种实现间无缝切换：

```csharp
var current = await _cacheProvider.IncrementAsync("visit:count");        // 1
current = await _cacheProvider.IncrementAsync("visit:count", 10);        // 11
current = await _cacheProvider.DecrementAsync("visit:count", 1);         // 10

// 需要过期时间时配合 ExpireAsync
await _cacheProvider.ExpireAsync("visit:count", TimeSpan.FromMinutes(1));
```

行为说明：

- key 不存在时从 0 开始累加；已有值不是整数时抛出异常
- 新建计数器**不设置过期时间**（不套用 `DefaultExpiry`，与 Redis `INCR` 语义对齐），需要过期请显式调用 `ExpireAsync`
- 通过本 Provider 写入的整数首次参与计数时保留原过期截止时间。直接通过 `IMemoryCache` 写入的条目无法读取原过期时间
- 并发调用各自返回本次操作的结果。`GetOrCreateAsync<long>` 命中计数器时直接读取当前值
- 计数溢出或减量为 `long.MinValue` 时抛出 `OverflowException`，计数保持不变
- 内存实现只保证**单节点**内的原子性；多实例部署请使用 `Common.Cache.Redis` 的分布式计数
- 计数器可通过 `GetAsync` / `GetAsync<long>` / `ExistAsync` / `RemoveAsync` 正常读取和删除

### 批量操作

```csharp
await _cacheProvider.RemoveAsync(new[] { "user:1", "user:2", "user:3" });

await _cacheProvider.RemoveMatchKeyAsync("user:*");

var allKeys = ((IMemoryCacheProvider)_cacheProvider).GetAllKeys();

var allValues = await ((IMemoryCacheProvider)_cacheProvider).GetAllAsync(allKeys);

await ((IMemoryCacheProvider)_cacheProvider).RemoveAllKeyAsync();
```

## 配置项

`MemoryCacheOptions` 提供以下配置：

- `DefaultExpiry`: 默认过期时间，默认值为 5 秒
- `CacheEmptyCollections`: 是否缓存空集合和空字符串，默认值为 `true`
- `FailThrowException`: 缓存读取/写入等缓存操作失败时是否抛出异常，默认值为 `true`。业务工厂方法自身抛出的异常始终透出，不受此配置吞掉。

## 行为说明

### 1. 合法默认值会被正常缓存

从当前实现开始，`0`、`false`、`DateTime.MinValue` 这类合法业务值会被正常缓存，不再被误判为空值。

```csharp
await _cacheProvider.SetAsync("bool:false", false);
var value = await _cacheProvider.GetAsync<bool>("bool:false"); // false
```

### 2. `CacheEmptyCollections` 只控制空集合和空字符串

当 `CacheEmptyCollections = false` 时：

- `null` 不会缓存
- 空字符串不会缓存
- 空集合不会缓存
- `0`、`false` 等合法默认值仍然会缓存

### 3. 异常处理可通过配置控制

从 `2.1.0` 开始，可通过 `FailThrowException` 配置控制缓存操作失败时的行为：

- `true`（默认）：记录日志并抛出异常，避免把真实故障误判成”缓存未命中”
- `false`：记录日志后降级处理。从 `3.1.0` 起，`GetOrCreateAsync` 缓存读失败时按"未命中"处理，回源执行工厂方法返回真实数据；缓存写失败时不影响已取得的数据返回（3.1.0 之前的版本会直接返回 `default`，可能把缓存故障放大为业务拿到假数据）

`FailThrowException` 只控制缓存读取、写入等缓存组件自身异常。`GetOrCreateAsync` 的工厂方法用于加载业务数据，工厂方法抛出的异常会始终原样透出，避免把数据库、远程服务或业务加载失败误判为缓存未命中。

关闭异常抛出后，普通读取失败返回默认值，写入、删除、设置过期和存在性检查失败返回 `false`，批量删除失败返回 0，批量读取失败返回空字典。批量操作不会撤销失败前已完成的删除。计数操作失败时始终抛出异常。

### 4. 并发访问同一个 Key 时会做单 Key 同步

同一个 Key 在高并发下首次未命中时，Provider 会按 Key 做同步，避免多个线程同时重复执行工厂方法。

回源期间可以通过 Provider 对同一个 Key 写入新值。当前调用仍返回工厂结果，缓存保留并发写入的新值。写入、删除、续期和整数向计数器的转换按 Key 互斥。直接操作 `IMemoryCache` 不参与该同步。

这能减少数据库或远程调用的重复压力。同步锁会在本次同 Key 等待队列结束后释放并清理，避免高基数 Key 长时间运行时持续占用锁对象。

### 5. `RemoveMatchKeyAsync` 使用通配符语义

`RemoveMatchKeyAsync` 不是正则表达式，而是通配符匹配：

- `*` 匹配任意多个字符
- `?` 匹配任意单个字符
- `[]` 匹配指定字符范围

示例：

```csharp
await _cacheProvider.RemoveMatchKeyAsync("user:*");
await _cacheProvider.RemoveMatchKeyAsync("order:2026-03-??");
```

### 6. `GetAllKeys` 只返回当前 Provider 管理的键

`GetAllKeys` 不再通过反射读取 `MemoryCache` 内部私有字段，而是返回通过当前 Provider 写入并跟踪的键集合。

这意味着：

- 通过 `IMemoryCache` 直接写入的键不会出现在 `GetAllKeys` 中
- 通过 Provider 删除、覆盖、驱逐的键会同步更新跟踪集合
- 实现更稳定，不依赖 .NET 运行时内部结构

### 7. `GetAllAsync` 只返回命中的键

`GetAllAsync` 从 2.1.1 起，只返回实际命中的 key，不存在的 key 不会以 `null` 值出现在结果字典中。

```csharp
await provider.SetAsync("ga:1", "v1");
var dict = await ((IMemoryCacheProvider)provider).GetAllAsync(new[] { "ga:1", "ga:missing" });
// dict 只包含 ga:1，不包含 ga:missing
```

## 注意事项

- 不建议使用 `IEnumerable<T>`、`IQueryable<T>`、`IAsyncEnumerable<T>` 作为 `GetOrCreateAsync<T>` 的 `T`
- 如果需要缓存集合，请优先使用 `List<T>` 或数组
- `SetAsync<T>(key, null)` 会返回 `false`，不会写入缓存

### 同时使用内存缓存与 Redis 缓存

`Common.Cache.MemoryCache` 和 `Common.Cache.Redis` 都会把各自的 Provider 注册到同一个 `ICacheProvider` 抽象上。由于 `ICacheProvider` 在依赖注入容器中只能绑定一个实现（`TryAdd` 不覆盖，先注册者占位），**两个包同时注册时，只有一个会真正绑定到 `ICacheProvider`**，另一个对 `ICacheProvider` 的绑定会被静默忽略。

如果需要在同一个项目里同时使用两种缓存，**不要注入 `ICacheProvider`，改为注入各自的具体接口**：

```csharp
// 注册两种缓存（顺序无关）
services.AddMemoryCacheStore();
services.AddRedisCacheStore();

public class MyService
{
    // 直接注入具体接口，两者共存不冲突
    public MyService(IMemoryCacheProvider memoryCache, IRedisProvider redisCache)
    {
        _memoryCache = memoryCache;
        _redisCache = redisCache;
    }
}
```

- `IMemoryCacheProvider`：内存缓存能力（含 `GetAllKeys`、`GetAllAsync`、`RemoveAllKeyAsync` 等本地特有方法）
- `IRedisProvider`：Redis 缓存能力（含发布订阅等 Redis 特有方法）

> 注：`ICacheProvider` 适合"项目只用单一缓存"的场景，作为默认抽象使用。两种缓存共存时，请使用上述具体接口。

## 版本更新记录

### 3.1.1

- 修复 `GetOrCreateAsync` 回填时覆盖并发写入的新值的问题。
- 修复续期与自增并发时计数回退，以及删除或驱逐旧条目时丢失新条目的键跟踪和过期时间的问题。
- 修复通配符删除对含换行符的键匹配不准确的问题。
- 未预先注册日志服务时，也能通过 `AddMemoryCacheStore` 解析缓存服务。

完整版本历史见 [CHANGELOG.md](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.Cache.MemoryCache/CHANGELOG.md)。
