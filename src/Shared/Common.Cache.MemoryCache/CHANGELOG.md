# Common.Cache.MemoryCache 变更记录

## 3.1.1

- 修复 `GetOrCreateAsync` 回填时覆盖并发写入的新值的问题。
- 修复续期与自增并发时计数回退，以及删除或驱逐旧条目时丢失新条目的键跟踪和过期时间的问题。
- 修复通配符删除对含换行符的键匹配不准确的问题。
- 未预先注册日志服务时，也能通过 `AddMemoryCacheStore` 解析缓存服务。

## 3.1.0

* **新增**：`IncrementAsync` / `DecrementAsync` 原子计数器（跟随 `Azrng.Cache.Core` 1.1.0），进程内 `Interlocked` 原子累加，仅单节点安全；失败始终抛出异常，不受 `FailThrowException` 影响
* **行为变更**：`FailThrowException = false` 时缓存读失败的降级行为由"返回 `default`"改为"回源执行工厂方法返回真实数据"（与 `Common.Cache.Redis` 对齐）。2.1.1 引入的"返回 default"会把缓存故障放大为业务拿到假数据，本次修正；缓存写失败时也不再丢弃已取得的数据
* **行为变更**：`MemoryCacheProvider` / `IMemoryCacheProvider` / `ICacheProvider` 注册生命周期由 Scoped 改为 Singleton（Provider 无实例状态，与 Redis 实现一致，单例服务可直接注入）
* 优化：`RemoveMatchKeyAsync` 的通配符正则增加 1 秒匹配超时；`[` 未闭合等非法模式抛出带原始模式信息的 `ArgumentException`
* 依赖升级：`Azrng.Cache.Core` 1.0.0 → 1.1.0

## 3.0.0

* **破坏性更新**：跟随 `Azrng.Cache.Core` 1.0.0，`GetAsync(string)` 返回 `Task<string?>`、`GetAsync<T>` 返回 `Task<T?>`，如实表达未命中返回 `null` 的语义
* 移除因旧接口非 null 契约而添加的 `!`（null-forgiving）
* **修复**：`GetOrCreateAsync` 不再把业务工厂方法异常当作缓存异常吞掉；即使 `FailThrowException = false`，工厂方法异常也会原样透出
* **修复**：单 Key 并发同步锁在等待队列结束后及时清理，避免高基数 Key 场景下锁对象持续增长
* 依赖升级：`Azrng.Cache.Core` 1.0.0

## 2.1.1

* **重命名（破坏性）**：`MemoryConfig` 重命名为 `MemoryCacheOptions`，并补全 XML 注释、启用 nullable
  * 迁移指引：将原 `Configure<MemoryConfig>` / `new MemoryConfig()` / `Action<MemoryConfig>` 全部替换为 `MemoryCacheOptions`
* **修复**：缓存组件异常且 `FailThrowException = false` 时，`GetOrCreateAsync` 不再重复调用工厂方法，改为返回 `default`，对齐文档承诺
* **修复**：`GetAllAsync` 不存在的 key 不再以 `null` 进入结果字典，改为只返回命中的 key
* **优化**：csproj 补充 `PackageLicenseExpression`、`RepositoryType`、符号包（`snupkg`）等发布元数据

## 2.1.0

* **新增**：`FailThrowException` 配置项，允许控制缓存操作失败时的行为
  * `true`（默认）：记录日志并抛出异常，与 2.0.0 行为一致
  * `false`：记录日志并返回默认值，不抛出异常，提供更灵活的错误处理策略
* **优化**：`GetOrCreateAsync` 支持 `FailThrowException` 配置，统一异常处理行为

## 2.0.0

* **破坏性更新**：`GetOrCreateAsync` 发生异常时不再吞掉异常并返回 `default`，改为记录日志后继续抛出异常
* **破坏性更新**：`RemoveMatchKeyAsync` 改为按通配符语义匹配，支持 `*`、`?`、`[]`，不再直接把输入当作正则表达式
* **破坏性更新**：`GetAllKeys` 改为返回当前 Provider 管理并跟踪的键，不再依赖反射读取 `MemoryCache` 内部私有字段
* 修复：支持缓存合法默认值，例如 `0`、`false`、`DateTime.MinValue`
* 修复：`GetOrCreateAsync` 增加单 Key 并发保护，避免并发未命中时重复执行工厂方法
* 修复：`RemoveAsync(IEnumerable<string>)` 过滤空 key 和重复 key，并返回更准确的删除数量
* 优化：依赖注入注册改为复用同一个作用域内的 `MemoryCacheProvider` 实例

## 1.3.2

* 更新异常信息输出

## 1.3.1

* 更新批量删除缓存的日志输出

## 1.3.0

* 修复 .NET 8 模糊匹配生效问题
* 引用 .NET 10 正式包

## 1.3.0-beta9

* 更新 .NET 10

## 1.3.0-beta8

* 修复设置不缓存空值时的问题

## 1.3.0-beta7

* 修复 GetOrCreateAsync 读取不到缓存仍写入的问题

## 1.3.0-beta6

* 更新命名空间

## 1.3.0-beta5

* 支持 .NET 9
* 移除对 netstandard2.1 的支持
* 更新注入方法 `AddMemoryCacheStore`

## 1.3.0-beta4

* 修改方法 `KeyDeleteInBatchAsync` 为 `RemoveMatchKeyAsync`
* 修改方法 `GetAllCacheKeys` 为 `GetAllKeys`
* 修改方法 `RemoveCacheAllAsync` 为 `RemoveAllKeyAsync`
