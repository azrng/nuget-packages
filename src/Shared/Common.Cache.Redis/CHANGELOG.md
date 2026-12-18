# Common.Cache.Redis 变更记录

## 3.1.1

- 修复 `GetOrCreateAsync` 回填时覆盖并发写入的新值的问题。替换反序列化失败的旧值需要 Redis 事务权限。
- 修复订阅初始化期间强制退订可能残留处理器的问题。
- 未预先注册日志服务时，也能通过 `AddRedisCacheStore` 解析缓存服务。

## 3.1.0

* **新增**：`IncrementAsync` / `DecrementAsync` 原子计数器（跟随 `Azrng.Cache.Core` 1.1.0），基于服务端 `INCRBY`，分布式安全；失败始终抛出异常，不受 `FailThrowException` 影响
* **修复**：连接退避窗口对排队中的连接任务生效——此前 Redis 故障时并发请求会在内部信号量上排队并逐个发起完整连接尝试（各自吃满连接超时），现在窗口内的排队任务直接快速失败
* **修复**：订阅数减到 0 触发的自动清理与并发新增订阅之间的竞态——此前极小概率出现"订阅成功但收不到消息"的静默失效
* **修复**：关闭订阅改为按 handler 精确退订，不再误伤同频道上并发新建订阅的处理器
* 优化：缓存未命中、发布成功日志从 Information 降为 Debug，减少热路径日志噪音
* 依赖升级：`Newtonsoft.Json` 13.0.1 → 13.0.3，`Azrng.Cache.Core` 1.0.0 → 1.1.0

## 3.0.0

* **破坏性更新**：跟随 `Azrng.Cache.Core` 1.0.0，`GetAsync(string)` 返回 `Task<string?>`、`GetAsync<T>` 返回 `Task<T?>`，如实表达未命中返回 `null` 的语义
* **重命名（破坏性）**：`RedisConfig` 重命名为 `RedisCacheOptions`，与 `Common.Cache.MemoryCache` 的 `MemoryCacheOptions` 命名风格统一
  * 迁移指引：将原 `Configure<RedisConfig>` / `new RedisConfig()` / `Action<RedisConfig>` 全部替换为 `RedisCacheOptions`
* **连接管理异步化（破坏性，仅影响直接使用 `RedisManage` 的场景）**：`RedisManage` 构造函数不再同步阻塞建立连接，改为启动后台连接；`Database`/`Subscriber` 同步属性改为 `GetDatabaseAsync()`/`GetSubscriberAsync()` 异步方法，`RedisManage` 新增 `IAsyncDisposable` 实现
  * 应用启动即开始连接，首次实际操作时等待后台连接结果（连接失败抛 `InvalidOperationException("redis连接不可用")`）
  * 消除了原构造函数 sync-over-async 在带同步上下文环境（测试宿主等）中的死锁风险
  * 消费方通过 `IRedisProvider`/`ICacheProvider` 使用，**无感知**；仅直接操作 `RedisManage` 内部属性的代码需适配
* 启用 `<Nullable>enable</Nullable>`
* 补充 `PackageLicenseExpression`、`RepositoryType`、符号包等发布元数据
* 依赖升级：`Azrng.Cache.Core` 1.0.0

## 2.1.0

* **新增**：`FailThrowException` 配置项，允许控制缓存操作失败时的行为
  * `true`（默认）：记录日志并抛出异常，与 2.0.0 行为一致
  * `false`：记录日志并返回默认值，不抛出异常，提供更灵活的错误处理策略
* **优化**：所有缓存操作（Get、Set、Remove、GetOrCreate、Exist、Expire等）统一支持 `FailThrowException` 配置

## 2.0.0

* **破坏性更新**：Redis 连接、读写、发布订阅失败时不再返回 `default`、`null`、`false`、`0`
  * 旧版本会把很多 Redis 故障静默降级成缓存未命中或默认值
  * 新版本会记录日志后直接抛出异常
  * 升级后如果业务之前依赖“失败即返回默认值”的行为，需要补充异常处理或显式降级逻辑
* **破坏性更新**：`RemoveMatchKeyAsync` 自动复用 `KeyPrefix`，避免模糊删除和普通读写的 key 语义不一致
* 修复：Redis 初始化失败被误记为成功的问题，连接失败时保留真实异常并按重试窗口快速失败
* 修复：`GetOrCreateAsync` / `SetAsync<T>` 现在支持缓存合法默认值，例如 `0`、`false`
* 修复：`SCAN` 游标改为 `ulong` 处理，避免大 keyspace 下的游标解析风险
* 优化：统一依赖注入生命周期，`ICacheProvider` / `IRedisProvider` 共享同一个单例实现
* 优化：发布订阅内部订阅者管理改为并发安全实现，完善取消订阅与最后一个订阅者退出时的清理
* 测试：新增无 Redis 依赖的单元测试，并将集成测试改为按环境变量启用

## 1.4.0

* **新增**：发布订阅功能支持
  * 支持频道订阅和模式订阅
  * 支持多订阅者管理
  * 支持通过订阅ID精确取消订阅
  * 支持强制取消所有订阅
* 优化：修复 GetOrCreateAsync 重复调用 GetKey 的问题
* 优化：改进 GetKey 方法的前缀检查逻辑

## 1.3.2

* 更新GetOrCreateAsync方法

## 1.3.1

* 更新异常信息输出

## 1.3.0

* 更新正式包

## 1.2.0-beta9

* 引用.Net10正式包

## 1.2.0-beta8

* 适配.net10

## 1.2.0-beta7

* 设置不缓存空值的时候问题修复

## 1.2.0-beta6

* 增加可设置是否存储空字符串或者空集合选项，默认存储

## 1.2.0-beta5

* 修复GetOrCreateAsync读取不到缓存还存储redis的问题

## 1.2.0-beta4

* 支持.Net9
* 增加扩展方法AddRedisCacheStore

## 1.2.0-beta-3

* 修改方法KeyDeleteInBatchAsync为RemoveMatchKeyAsync

## 1.2.0-beta2

* 依赖基类包：Azrng.Cache.Core
* 优化代码

## 1.2.0-beta1

* 支持netstandard2.1;net6.0;net7.0;net8.0
* 将公共的缓存接口定义封装

## 1.1.1

* 修改redis操作管理类

## 1.1.0

* 更新版本为5.0

## 1.0.0

* 3.1版本的redis公共库
