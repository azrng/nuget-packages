# Common.Cache.Redis 项目架构与原理说明

## 项目概述

`Common.Cache.Redis` 是一个基于 `StackExchange.Redis` 的 Redis 缓存封装库，提供了简洁易用的缓存操作接口和完整的发布订阅功能支持。

## 技术栈

- **核心依赖**: `StackExchange.Redis` 2.9.32
- **序列化**: `Newtonsoft.Json` 13.0.1
- **框架支持**: .NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0
- **基础抽象**: `Azrng.Cache.Core`

## 项目结构

```
Common.Cache.Redis/
├── RedisCacheOptions.cs              # Redis 配置类
├── RedisManage.cs                    # Redis 连接管理
├── RedisTransport.cs                 # Redis 传输抽象与 StackExchange.Redis 适配层
├── RedisProvider.cs                  # 缓存提供者核心实现
├── IRedisProvider.cs                 # Redis 提供者接口
├── ChannelSubscription.cs            # 发布订阅内部类
├── ServiceCollectionExtensions.cs    # 依赖注入扩展
└── ExceptionExtension.cs             # 异常扩展工具类
```

## 核心组件

### 1. RedisCacheOptions - 配置管理

**文件**: [RedisCacheOptions.cs](RedisCacheOptions.cs)

配置类，封装 Redis 连接和行为配置：

| 配置项 | 类型 | 默认值 | 说明 |
|--------|------|--------|------|
| `ConnectionString` | string | `localhost:6379,DefaultDatabase=0` | Redis 连接字符串 |
| `KeyPrefix` | string | `default` | Key 前缀，用于隔离不同应用的数据 |
| `InitErrorIntervalSecond` | int | `10` | 连接失败后重试间隔（秒） |
| `CacheEmptyCollections` | bool | `true` | 是否缓存空集合和空字符串 |

### 2. RedisManage - 连接管理

**文件**: [RedisManage.cs](RedisManage.cs)

负责 Redis 连接的生命周期管理。

#### 关键设计

```mermaid
classDiagram
    class RedisManage {
        -ConnectionMultiplexer _connection
        -IRedisDatabase _database
        -IRedisSubscriber _subscriber
        -SemaphoreSlim _semaphoreSlim
        -Task _initialConnectTask
        -DateTimeOffset _nextRetryAt
        +ConnectionMultiplexer ConnectionMultiplexer
        +GetDatabaseAsync() Task~IRedisDatabase~
        +GetSubscriberAsync() Task~IRedisSubscriber~
        -ConnectAsync() Task
        -EnsureConnectedAsync() Task
        +Dispose() void
        +DisposeAsync() ValueTask
    }
```

#### 核心机制

1. **双重锁定连接初始化**
   - 使用 `SemaphoreSlim` 确保连接只创建一次
   - 避免多线程同时初始化连接

2. **自动重试机制**
   - 连接失败时记录时间戳
   - 在配置的时间间隔内拒绝连接请求，快速失败
   - 超过间隔后自动尝试重连
   - 已建立的 `ConnectionMultiplexer` 仍依赖 StackExchange.Redis 内部自动重连；本包只记录连接事件日志，不在事件回调中主动重建连接

3. **后台连接 + 首次操作等待**
   - 构造函数启动后台连接（`Task.Run(ConnectAsync)`），不阻塞构造
   - 首次实际操作（`GetDatabaseAsync`/`GetSubscriberAsync`）等待后台连接完成后再执行
   - 连接失败时抛 `InvalidOperationException("redis连接不可用")`
   - 消除原构造函数 sync-over-async 在带同步上下文环境中的死锁风险

4. **失败语义修正**
   - 初始化失败不会再记录“连接成功”日志
   - 连接失败时保留原始异常，并在重试窗口内快速失败
   - `Database` 与 `Subscriber` 共用同一条连接生命周期

5. **释放语义**
   - `RedisManage` 同时支持 `Dispose()` 与 `DisposeAsync()`
   - 释放时会取消并等待正在进行的连接任务，避免连接任务在资源释放后继续写入内部字段
   - 推荐宿主优先走 `DisposeAsync()`；同步 `Dispose()` 会同步等待连接任务结束，若底层连接握手长时间不返回，调用线程也会被阻塞

6. **连接事件日志**
   - `StackExchangeRedisConnection` 订阅 `ConnectionFailed`、`ConnectionRestored`、`ErrorMessage`、`InternalError`
   - 事件回调只记录日志，帮助排查连接抖动和 Redis 内部错误
   - 释放连接时会解绑事件处理器，避免连接包装对象释放后继续收到回调

### 3. RedisProvider - 缓存核心实现

**文件**: [RedisProvider.cs](RedisProvider.cs)

实现 `ICacheProvider` 和 `IRedisProvider` 接口，提供所有缓存操作。

#### 架构图

```mermaid
graph TB
    subgraph "RedisProvider 核心功能"
        A[基础缓存操作]
        B[批量操作]
        C[模糊匹配删除]
        D[发布订阅]
    end

    A --> A1[GetAsync]
    A --> A2[SetAsync]
    A --> A3[GetOrCreateAsync]
    A --> A4[RemoveAsync]
    A --> A5[ExistAsync]
    A --> A6[ExpireAsync]

    B --> B1[批量删除]

    C --> C1[RemoveMatchKeyAsync<br/>使用 SCAN 命令]

    D --> D1[PublishAsync]
    D --> D2[SubscribeAsync]
    D --> D3[UnsubscribeAsync]
    D --> D4[SubscribePatternAsync]
```

#### 关键功能实现

##### 3.1 Key 前缀处理

```csharp
private string GetKey(string key)
{
    // 检查 key 是否已包含前缀（避免重复添加）
    var fullPrefix = _redisConfig.KeyPrefix + ":";
    if (key.StartsWith(fullPrefix, StringComparison.Ordinal))
        return key;
    return fullPrefix + key;
}
```

**设计要点**:
- 使用 `OrdinalComparison` 确保前缀检查的性能
- 智能检测已包含前缀的 key，避免重复添加

##### 3.2 空值缓存控制

```csharp
private bool ShouldCacheValue<T>(T value)
{
    // 仅 null 不缓存
    if (value == null)
        return false;

    // 根据配置决定是否缓存空集合
    return _redisConfig.CacheEmptyCollections || !IsEmptyCollectionOrString(value);
}
```

**支持场景**:
- **合法默认值可缓存**: `0`、`false`、`DateTime.MinValue` 等不会再被误判为未命中
- **禁用空值缓存**: 节省 Redis 内存，空值不存储

##### 3.3 GetOrCreateAsync 缓存穿透保护

```csharp
public async Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> getData, TimeSpan? expiry = null)
{
    var redisKey = GetKey(key);
    var database = await _redisManage.GetDatabaseAsync();
    var rawValue = await database.StringGetAsync(redisKey);

    if (!rawValue.IsNull && TryReadCacheValue(rawValue, out T? cached))
        return cached;

    // 缓存未命中，从数据源获取
    var value = await getData();

    // 按最初读取的状态有条件地回填
    if (ShouldCacheValue(value))
        await database.TryFillAsync(redisKey, rawValue, JsonConvert.SerializeObject(value), expiry);

    return value;
}
```

键缺失时使用 `SET NX`。反序列化失败时通过 Redis 事务检查原值仍相同再替换。回填条件不满足时，当前调用返回工厂结果，缓存保留并发写入的值。

##### 3.4 模糊匹配删除 (SCAN 策略)

使用 Redis `SCAN` 命令而非 `KEYS`，避免阻塞：

```csharp
private async Task<RedisKey[]> SearchRedisKeys(string prefixMatchStr)
{
    var keys = new HashSet<RedisKey>();
    ulong nextCursor = 0;

    do {
        var scanResult = await _database.ScanAsync(nextCursor, prefixMatchStr, 1000);
        nextCursor = scanResult.Cursor;
        keys.UnionWith(scanResult.Keys);
    } while (nextCursor != 0);

    return keys.ToArray();
}
```

**优势**:
- `SCAN` 是增量迭代，不会阻塞 Redis 服务器
- 每次迭代 1000 条，平衡性能和网络开销
- 模糊删除通过 `GetScanPattern` 转义配置前缀，后缀保留通配符语义

### 4. 发布订阅架构

内部字典键分别带有 `literal:` 和 `pattern:` 前缀。Redis 接收原始频道名或模式。

**文件**: [RedisProvider.cs:464-827](RedisProvider.cs#L464-L827), [ChannelSubscription.cs](ChannelSubscription.cs)

#### 架构设计

```mermaid
graph TB
    subgraph "发布订阅组件"
        subgraph "RedisProvider"
            RP[RedisProvider]
            AS[_activeSubscriptions<br/>ConcurrentDictionary]
        end

        subgraph "ChannelSubscription"
            CS[ChannelSubscription]
            SI[SubscriberInfo]
        end

        subgraph "Redis Server"
            SUB[Subscriber]
            PUB[Publish]
        end
    end

    RP --> AS
    AS --> CS
    CS --> SI
    RP --> SUB
    RP --> PUB
```

#### 核心类

##### ChannelSubscription

管理单个 Redis 频道的多个本地订阅者：

```csharp
internal sealed class ChannelSubscription
{
    private readonly ConcurrentDictionary<Guid, SubscriberInfo> _subscribers = new();
    private readonly object _stateLock = new();   // "添加订阅者"与"进入关闭状态"互斥
    private int _isClosing;

    public string Channel { get; }
    public CancellationTokenSource CancellationTokenSource { get; }
    public Action<RedisChannel, RedisValue>? RedisHandler { get; set; }  // 用于关闭时按 handler 精确退订
    public int SubscriberCount => _subscribers.Count;

    public bool TryAddSubscriber(SubscriberInfo subscriber) { ... }
    public bool RemoveSubscriber(Guid subscriberId, out SubscriberInfo subscriber, out int remainingCount) { ... }
    public bool TryBeginClose() { ... }
    public bool TryBeginCloseIfEmpty() { ... }    // 仅订阅者为 0 时取得关闭权，防止清掉并发新增的订阅者
    public void Broadcast(RedisChannel channel, RedisValue value, ILogger logger) { ... }
}
```

##### SubscriberInfo

单个订阅者的信息：

```csharp
internal class SubscriberInfo
{
    public Guid Id { get; set; }                              // 订阅唯一ID
    public Action<RedisValue> Handler { get; set; }           // 消息处理回调
    public CancellationToken CancellationToken { get; set; }  // 取消令牌
}
```

#### 发布流程

```mermaid
sequenceDiagram
    participant Client
    participant RedisProvider
    participant Redis
    participant Subscribers

    Client->>RedisProvider: PublishAsync<T>(channel, message)
    RedisProvider->>RedisProvider: JsonConvert.SerializeObject(message) // JSON序列化
    RedisProvider->>Redis: subscriber.PublishAsync(channel, jsonMessage)
    Redis-->>RedisProvider: 返回订阅者数量
    Redis-->>Client: 返回订阅者数量
```

#### 订阅流程

```mermaid
sequenceDiagram
    participant Client
    participant RedisProvider
    participant ChannelSubscription
    participant Redis
    participant Subscriber

    Client->>RedisProvider: SubscribeAsync<T>(channel, handler)
    RedisProvider->>RedisProvider: 生成 subscriptionId = Guid.NewGuid()

    alt 首次订阅该频道
        RedisProvider->>ChannelSubscription: 创建新 ChannelSubscription
        ChannelSubscription->>Redis: subscriber.Subscribe(channel)
        Redis-->>ChannelSubscription: 订阅成功
    end

    RedisProvider->>ChannelSubscription: AddSubscriber(subscriberInfo)
    RedisProvider->>RedisProvider: 启动监控任务监听 CancellationToken

    par 消息广播
        Redis-->>ChannelSubscription: 接收到消息
        ChannelSubscription->>Subscriber: 遍历调用 Handler(message)
    end

    Note over Client,Subscriber: 当 CancellationToken 取消时<br/>自动移除订阅者
```

#### 关键设计要点

1. **多订阅者支持**
   - 同一频道可以有多个订阅者
   - 使用 `ConcurrentDictionary` 管理频道订阅
   - 使用 `ConcurrentDictionary` 管理订阅者列表

2. **订阅 ID 管理**
   ```csharp
   var subscriptionId = Guid.NewGuid();
   var subscriberInfo = new SubscriberInfo { Id = subscriptionId, ... };
   subscription.AddSubscriber(subscriberInfo);
   ```

3. **自动清理机制**
   - 每个订阅者绑定一个 `CancellationToken`
   - 后台任务监控取消令牌
   - 取消时自动移除订阅者
   - 最后一个订阅者离开时取消 Redis 订阅
   - 强制退订与初始化重叠时，等待底层订阅建立后再移除该订阅的处理器

4. **线程安全**
   - 频道级别使用 `ConcurrentDictionary`
   - 订阅者级别使用原子添加/移除与关闭标记
   - 消息广播使用快照避免枚举期间修改
   - 取消订阅与“最后一个订阅者退出”清理流程可以并发安全执行

5. **模式订阅**
   - 支持 `*`, `?`, `[]` 通配符
   - 使用 `RedisChannel.Pattern()` 订阅
   - 回调中包含实际频道名称

### 5. 依赖注入配置

**文件**: [ServiceCollectionExtensions.cs](ServiceCollectionExtensions.cs)

```csharp
public static IServiceCollection AddRedisCacheStore(
    this IServiceCollection services,
    Action<RedisCacheOptions> action = null)
{
    services.Configure(action ?? (config => { }));
    services.AddSingleton<RedisManage>();
    services.AddSingleton<IRedisProvider, RedisProvider>();
    services.AddSingleton<ICacheProvider>(sp => sp.GetRequiredService<IRedisProvider>());
    return services;
}
```

**注册策略**:
- `RedisManage`: 单例，整个应用共享一个连接
- `RedisProvider`: 单例，共享缓存提供者实例
- `ICacheProvider`: 复用同一个 `IRedisProvider` 单例实例，避免生命周期冲突

## 数据流转

### 缓存写入流程

```mermaid
flowchart TD
    A[调用 SetAsync] --> B[GetKey 添加前缀]
    B --> C{ShouldCacheValue?}
    C -->|true| D[原文或 JSON 编码]
    C -->|false| E[返回 false]
    D --> F[StringSetAsync 写入 Redis]
    F --> G[返回 true]
```

### 缓存读取流程

```mermaid
flowchart TD
    A[调用 GetAsync] --> B[GetKey 添加前缀]
    B --> C[StringGetAsync 读取 Redis]
    C --> D{值存在?}
    D -->|true| E[TryReadCacheValue 解码]
    D -->|false| F[返回 default]
    E --> G[返回结果]
```

### GetOrCreate 流程

```mermaid
flowchart TD
    A[调用 GetOrCreateAsync] --> B[GetKey 添加前缀]
    B --> C[StringGetAsync 尝试读取缓存]
    C --> D{缓存命中?}
    D -->|是| E[TryReadCacheValue 解码]
    D -->|否| F[执行 getData 获取数据]
    F --> G{ShouldCacheValue?}
    G -->|是| H[序列化并写入缓存]
    G -->|否| I[记录日志，跳过缓存]
    H --> J[返回数据]
    E --> J
    I --> J
```

## 错误处理

### 异常处理策略

1. **连接失败处理**
   - 初始化失败不抛出异常
   - 记录错误日志和时间戳
   - 后续操作在配置间隔内快速失败

2. **操作异常处理**
   - 所有 Redis 操作都有 try-catch
   - 仅记录异常类型，不记录异常原文、连接字符串或缓存内容
   - 普通读写按 `FailThrowException` 决定抛出或降级，计数失败始终抛出

3. **序列化异常**
   - JSON 序列化/反序列化失败记录日志
   - 反序列化失败时视为缓存未命中：`GetAsync<T>` 返回 `default`，`GetOrCreateAsync<T>` 继续执行数据工厂
   - 缓存字符串按原文读取，兼容旧版 JSON 字符串。发布订阅独立使用 JSON 编解码。

## 性能优化

1. **连接复用**: 单例 `RedisManage`，整个应用共享连接
2. **批量操作**: 支持批量删除缓存
3. **SCAN 代替 KEYS**: 避免阻塞 Redis 服务器
4. **异步操作**: 所有 I/O 操作都是异步的
5. **前缀检查优化**: 使用 `OrdinalComparison` 提高性能

## 线程安全

| 组件 | 线程安全机制 |
|------|-------------|
| `RedisManage` | `SemaphoreSlim` 保护连接初始化 |
| `_activeSubscriptions` | `ConcurrentDictionary` 原子操作 |
| `ChannelSubscription._subscribers` | `ConcurrentDictionary` + 关闭标记 |
| `RedisProvider` | 无状态方法调用，线程安全 |

## 扩展性

### 接口抽象

项目依赖 `Azrng.Cache.Core` 中的 `ICacheProvider` 接口：

```csharp
public interface ICacheProvider
{
    Task<string> GetAsync(string key);
    Task<T> GetAsync<T>(string key);
    Task<T> GetOrCreateAsync<T>(string key, Func<T> getData, TimeSpan? expiry = null);
    Task<T> GetOrCreateAsync<T>(string key, Func<Task<T>> getData, TimeSpan? expiry = null);
    Task<bool> SetAsync(string key, string value, TimeSpan? expiry = null);
    Task<bool> SetAsync<T>(string key, T value, TimeSpan? expiry = null);
    Task<bool> RemoveAsync(string key);
    Task<int> RemoveAsync(IEnumerable<string> keys);
    Task<bool> RemoveMatchKeyAsync(string prefixMatchStr);
    Task<bool> ExpireAsync(string key, TimeSpan expire);
    Task<bool> ExistAsync(string key);
}
```

`IRedisProvider` 继承 `ICacheProvider` 并扩展发布订阅功能。

## 版本历史

- **2.0.0**: 连接失败语义改为显式抛异常，属于破坏性更新；同时修复默认值缓存、前缀模糊删除、发布订阅并发安全与测试体系
- **1.4.0**: 发布订阅功能支持
- **1.3.2**: 更新 GetOrCreateAsync 方法
- **1.2.0-beta6**: 增加可设置是否存储空字符串或空集合选项
- **1.2.0-beta2**: 依赖基类包 Azrng.Cache.Core

## 总结

`Common.Cache.Redis` 是一个设计良好的 Redis 缓存封装库，具有以下特点：

1. **简洁易用**: 统一的 `ICacheProvider` 接口
2. **功能完整**: 支持基础缓存、批量操作、模糊匹配删除、发布订阅
3. **健壮可靠**: 完善的错误处理和自动重连机制
4. **高性能**: 连接复用、异步操作、SCAN 策略
5. **线程安全**: 多处使用并发控制保证线程安全
6. **灵活配置**: 支持空值缓存控制、Key 前缀、重试间隔等配置
