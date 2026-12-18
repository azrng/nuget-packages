# Common.Cache.Redis

这是一个基于 StackExchange.Redis 的 Redis 缓存封装库，提供了更加便捷的缓存操作接口。

## 功能特性

- 基于 StackExchange.Redis 实现
- 支持多种缓存操作方法
- 支持缓存空值配置
- 支持批量操作
- 支持模糊匹配删除
- 支持 Key 前缀配置
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0
- **支持发布/订阅功能**

## 安装

通过 NuGet 安装:

```
Install-Package Common.Cache.Redis
```

或通过 .NET CLI:

```
dotnet add package Common.Cache.Redis --version 3.1.0
```

## 使用方法

### 基本配置

在 Program.cs 中配置服务：

```csharp
// 使用推荐的新方法
services.AddRedisCacheStore(options =>
{
    options.ConnectionString = "localhost:6379,DefaultDatabase=0";
    options.KeyPrefix = "myapp";
    options.CacheEmptyCollections = true; // 是否缓存空集合和空字符串数据
    options.InitErrorIntervalSecond = 10; // 连接失败后的快速失败重试间隔（秒）
    options.FailThrowException = true; // 缓存操作失败时是否抛出异常（默认为true）
});

// 或使用旧方法（已过时）
services.AddRedisCacheService(options =>
{
    options.ConnectionString = "localhost:6379,DefaultDatabase=0";
    options.KeyPrefix = "myapp";
    options.CacheEmptyCollections = true; // 是否缓存空集合和空字符串数据
    options.InitErrorIntervalSecond = 10; // 连接失败后的快速失败重试间隔（秒）
    options.FailThrowException = true; // 缓存操作失败时是否抛出异常（默认为true）
});
```

> 提示：如果希望应用启动时 Redis 暂不可用也继续在后台重试，可以在连接字符串中追加 `abortConnect=false`。

### 在服务中使用

注入 [ICacheProvider](../Azrng.Cache.Core/ICacheProvider.cs) 或 [IRedisProvider](IRedisProvider.cs) 接口并在代码中使用：

```csharp
public class MyService
{
    private readonly ICacheProvider _cacheProvider;

    public MyService(ICacheProvider cacheProvider)
    {
        _cacheProvider = cacheProvider;
    }

    public async Task<string> GetDataAsync(string key)
    {
        // 获取缓存
        var cachedValue = await _cacheProvider.GetAsync<string>(key);
        if (cachedValue != null)
        {
            return cachedValue;
        }

        // 获取实际数据
        var data = await GetDataFromDatabase(key);

        // 设置缓存
        await _cacheProvider.SetAsync(key, data, TimeSpan.FromMinutes(10));

        return data;
    }

    public async Task<T> GetOrCreateDataAsync<T>(string key, Func<Task<T>> factory)
    {
        // 获取或创建缓存
        return await _cacheProvider.GetOrCreateAsync(key, factory, TimeSpan.FromMinutes(10));
    }
}
```

### 并发回填

`GetOrCreateAsync` 在键缺失时使用 `SET NX` 回填。若缓存内容反序列化失败，修复原值需要 Redis 事务权限（包括 `WATCH`、`MULTI`、`EXEC`）。回源期间若已有其他请求写入新值，当前调用仍返回工厂结果，缓存保留新值。

### 字符串兼容性

字符串读写重载可交叉使用，`GetOrCreateAsync<string>` 也能读取普通字符串。空字符串在启用 `CacheEmptyCollections` 时视为命中。非泛型写入保留原文，两端带双引号的文本会再编码一层以保留引号。泛型写入、`GetOrCreateAsync` 和发布订阅仍使用 JSON。

旧版泛型写入的 JSON 字符串与旧版非泛型写入的合法 JSON 字符串原文无法区分。读取时优先解码 JSON。如果旧数据依赖保留最外层双引号，请在升级后重新写入相应键。

### 批量操作

```csharp
// 批量删除缓存
var keysToDelete = new[] { "key1", "key2", "key3" };
await _cacheProvider.RemoveAsync(keysToDelete);

// 模糊匹配删除
await _cacheProvider.RemoveMatchKeyAsync("user_*");
```

`RemoveMatchKeyAsync` 会将 `KeyPrefix` 视为字面量，仅在调用方提供的匹配部分解释通配符。
例如配置 `KeyPrefix = "myapp"` 时，`RemoveMatchKeyAsync("user_*")` 会匹配 `myapp:user_*`。

> 注意：`RemoveMatchKeyAsync` 基于 `SCAN` + 多 key `DEL` 实现，适用于单机 / 主从部署；Redis Cluster 下多 key 跨 slot 操作会失败，不支持该方法。

### 原子计数器

`IncrementAsync` / `DecrementAsync` 基于 Redis 服务端 `INCRBY` 实现，多实例并发下计数依然准确，适合限流、序号生成、访问计数等场景：

```csharp
// key 不存在时从 0 开始
var current = await _cacheProvider.IncrementAsync("visit:count");        // 1
current = await _cacheProvider.IncrementAsync("visit:count", 10);        // 11
current = await _cacheProvider.DecrementAsync("visit:count", 1);         // 10

// 需要过期时间时配合 ExpireAsync（例如限流窗口）
if (await _cacheProvider.IncrementAsync("rate:user1") == 1)
{
    await _cacheProvider.ExpireAsync("rate:user1", TimeSpan.FromMinutes(1));
}
```

行为说明：

- key 不存在时从 0 开始累加；已有值不是整数（如普通 JSON 字符串）时抛出异常
- 新建计数器不设置过期时间（与 Redis `INCR` 语义一致），需要过期请显式调用 `ExpireAsync`
- **计数错误不可降级**：该方法失败时始终抛出异常，不受 `FailThrowException` 配置影响（返回假计数会破坏限流等场景的正确性）
- 减量为 `long.MinValue` 时无法取负，抛出 `OverflowException`，计数不变
- 计数器 key 与其他缓存 key 一样自动应用 `KeyPrefix`

### 发布订阅功能

Common.Cache.Redis 提供了完整的 Redis 发布订阅功能支持，支持频道订阅和模式订阅。

#### 发布消息

```csharp
// 发布简单字符串消息
var subscriberCount = await _redisProvider.PublishAsync("user-channel", "Hello World");

// 发布对象消息（会自动序列化为 JSON）
var user = new UserInfo { Name = "张三", Age = 25 };
await _redisProvider.PublishAsync("user-channel", user);
```

#### 订阅频道

订阅频道会返回一个订阅ID，可以用于后续取消订阅：

```csharp
// 订阅频道，返回订阅ID
var subscriptionId = await _redisProvider.SubscribeAsync<string>("user-channel", message =>
{
    Console.WriteLine($"收到消息: {message}");
});

// 订阅对象消息
await _redisProvider.SubscribeAsync<UserInfo>("user-channel", user =>
{
    Console.WriteLine($"用户: {user.Name}, 年龄: {user.Age}");
});
```

#### 多订阅者支持

同一频道可以有多个订阅者，每个订阅者都会收到消息：

```csharp
// 订阅者1
var subscriptionId1 = await _redisProvider.SubscribeAsync<string>("news-channel", message =>
{
    Console.WriteLine($"订阅者1收到: {message}");
});

// 订阅者2
var subscriptionId2 = await _redisProvider.SubscribeAsync<string>("news-channel", message =>
{
    Console.WriteLine($"订阅者2收到: {message}");
});

// 发布消息，两个订阅者都会收到
await _redisProvider.PublishAsync("news-channel", "Breaking news!");
```

#### 取消订阅

有两种方式取消订阅：

**1. 取消特定订阅者**

```csharp
// 取消指定ID的订阅
await _redisProvider.UnsubscribeAsync("user-channel", subscriptionId);
```

**2. 强制取消频道所有订阅**

```csharp
// 强制取消该频道的所有订阅（紧急情况使用）
await _redisProvider.UnsubscribeAllAsync("user-channel");
```

#### 使用取消令牌自动取消

推荐使用 `CancellationToken` 来管理订阅生命周期：

```csharp
using var cts = new CancellationTokenSource();

// 订阅并传入取消令牌
var subscriptionId = await _redisProvider.SubscribeAsync<string>("user-channel", message =>
{
    Console.WriteLine($"收到消息: {message}");
}, cts.Token);

// 当不再需要订阅时，取消令牌
cts.Cancel(); // 订阅会自动清理
```

#### 模式订阅

支持通配符模式订阅，可以匹配多个频道：

```csharp
// 订阅所有以 "user:" 开头的频道
var subscriptionId = await _redisProvider.SubscribePatternAsync<UserInfo>("user:*", (channel, user) =>
{
    Console.WriteLine($"频道 {channel} 收到用户消息: {user.Name}");
});

// 发布到不同频道
await _redisProvider.PublishAsync("user:1", new UserInfo { Name = "张三" });
await _redisProvider.PublishAsync("user:2", new UserInfo { Name = "李四" });
// 两个消息都会被接收到
```

**模式通配符规则：**
- `*` 匹配多个任意字符
- `?` 匹配单个任意字符
- `[]` 匹配指定范围内的字符

例如：
- `user_*` 匹配所有以 "user_" 开头的频道
- `user:_?` 匹配类似 "user:_a", "user:_1" 的频道
- `user:[1-3]` 匹配 user:_1, user:_2, user:_3

**取消模式订阅：**

```csharp
// 取消指定模式订阅
await _redisProvider.UnsubscribePatternAsync("user:*", subscriptionId);

// 强制取消模式所有订阅
await _redisProvider.UnsubscribePatternAllAsync("user:*");
```

#### 完整示例

```csharp
public class NewsService
{
    private readonly IRedisProvider _redisProvider;

    public NewsService(IRedisProvider redisProvider)
    {
        _redisProvider = redisProvider;
    }

    // 发布新闻
    public async Task PublishNewsAsync(string category, string news)
    {
        var channel = $"news:{category}";
        await _redisProvider.PublishAsync(channel, news);
        Console.WriteLine($"已发布新闻到频道 {channel}");
    }

    // 订阅新闻
    public async Task<Guid> SubscribeNewsAsync(string category, CancellationToken cancellationToken = default)
    {
        var channel = $"news:{category}";
        var subscriptionId = await _redisProvider.SubscribeAsync<string>(channel, news =>
        {
            Console.WriteLine($"[{category}] 收到新闻: {news}");
            // 处理接收到的新闻...
        }, cancellationToken);

        Console.WriteLine($"已订阅频道 {channel}，订阅ID: {subscriptionId}");
        return subscriptionId;
    }

    // 订阅所有类别的新闻
    public async Task<Guid> SubscribeAllNewsAsync(CancellationToken cancellationToken = default)
    {
        var pattern = "news:*";
        var subscriptionId = await _redisProvider.SubscribePatternAsync<string>(pattern, (channel, news) =>
        {
            var category = channel.Replace("news:", "");
            Console.WriteLine($"[{category}] 收到新闻: {news}");
        }, cancellationToken);

        Console.WriteLine($"已订阅所有新闻频道，订阅ID: {subscriptionId}");
        return subscriptionId;
    }
}

// 使用示例
var newsService = new NewsService(redisProvider);

// 发布新闻
await newsService.PublishNewsAsync("sports", "今日足球比赛结果");
await newsService.PublishNewsAsync("tech", "新款智能手机发布");

// 订阅体育新闻
using var cts = new CancellationTokenSource();
await newsService.SubscribeNewsAsync("sports", cts.Token);

// 订阅所有新闻
await newsService.SubscribeAllNewsAsync(cts.Token);
```

#### 注意事项

1. **订阅者数量**：`PublishAsync` 返回的订阅者数量是 Redis 服务器看到的连接数，可能与本地订阅者数量不同
2. **多订阅者**：同一频道的多个订阅者共享同一个 Redis 连接，但都能独立接收消息
3. **取消清理**：当最后一个订阅者取消后，Redis 订阅会自动清理
4. **线程安全**：订阅和取消操作都是线程安全的
5. **异常处理**：订阅回调中的异常会被捕获并记录，不会影响其他订阅者

### 行为说明

- 普通频道和模式订阅分别管理，名称中包含 `pattern:` 的频道不会与模式共享处理器。
- 日志不输出连接字符串、缓存数据预览、序列化对象或异常原文。请勿在键名和频道名中包含敏感数据。
- 反序列化失败会记录错误日志并按缓存未命中处理，`GetAsync<T>` 返回 `default`，`GetOrCreateAsync<T>` 会继续执行数据工厂。
- `RedisManage` 同时实现 `IDisposable` 和 `IAsyncDisposable`。应用宿主释放服务提供者时建议优先使用异步释放路径；同步 `Dispose()` 会等待正在进行的连接任务结束，若底层 Redis 连接握手长时间不返回，调用线程也会同步等待。
- 底层 `ConnectionMultiplexer` 会记录 `ConnectionFailed`、`ConnectionRestored`、`ErrorMessage`、`InternalError` 事件，便于排查连接抖动；这些事件只用于日志观测，不会触发额外的连接重建。

### 同时使用内存缓存与 Redis 缓存

`Common.Cache.Redis` 和 `Common.Cache.MemoryCache` 都会把各自的 Provider 注册到同一个 `ICacheProvider` 抽象上。由于 `ICacheProvider` 在依赖注入容器中只能绑定一个实现（`TryAdd` 不覆盖，先注册者占位），**两个包同时注册时，只有一个会真正绑定到 `ICacheProvider`**，另一个对 `ICacheProvider` 的绑定会被静默忽略。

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

- `IRedisProvider`：Redis 缓存能力（含发布订阅等 Redis 特有方法）
- `IMemoryCacheProvider`：内存缓存能力（含 `GetAllKeys`、`GetAllAsync`、`RemoveAllKeyAsync` 等本地特有方法）

> 注：`ICacheProvider` 适合"项目只用单一缓存"的场景，作为默认抽象使用。两种缓存共存时，请使用上述具体接口。

### 配置选项

[RedisCacheOptions](RedisCacheOptions.cs) 类提供了以下配置选项：

- `ConnectionString`: Redis 连接字符串
- `KeyPrefix`: Key 前缀
- `InitErrorIntervalSecond`: 初始化错误间隔时间（秒）
- `CacheEmptyCollections`: 是否缓存空集合和空字符串数据（默认为 `true`）
- `FailThrowException`: 缓存操作失败时是否抛出异常（默认为 `true`）

### 模糊匹配规则

模糊匹配支持以下通配符：

- `*` 表示可以匹配多个任意字符
- `?` 表示可以匹配单个任意字符
- `[]` 表示可以匹配指定范围内的字符

例如：
- `user_*` 匹配所有以 "user_" 开头的键
- `user_?` 匹配类似 "user_a", "user_1" 这样的键
- `user_[1-9]` 匹配 user_1 到 user_9 的键

## 集成测试

将测试进程的 `COMMON_CACHE_REDIS_TEST_CONNECTION` 设置为独立 Redis 实例的连接字符串。未设置或留空时仅运行单元测试，集成测试自动跳过。

## 版本更新记录

* 3.1.0
  * **新增**：`IncrementAsync` / `DecrementAsync` 原子计数器（跟随 `Azrng.Cache.Core` 1.1.0），基于服务端 `INCRBY`，分布式安全；失败始终抛出异常，不受 `FailThrowException` 影响
  * **修复**：连接退避窗口对排队中的连接任务生效——此前 Redis 故障时并发请求会在内部信号量上排队并逐个发起完整连接尝试（各自吃满连接超时），现在窗口内的排队任务直接快速失败
  * **修复**：订阅数减到 0 触发的自动清理与并发新增订阅之间的竞态——此前极小概率出现"订阅成功但收不到消息"的静默失效
  * **修复**：关闭订阅改为按 handler 精确退订，不再误伤同频道上并发新建订阅的处理器
  * 优化：缓存未命中、发布成功日志从 Information 降为 Debug，减少热路径日志噪音
  * 依赖升级：`Newtonsoft.Json` 13.0.1 → 13.0.3，`Azrng.Cache.Core` 1.0.0 → 1.1.0
* 3.0.0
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
* 2.1.0
  * **新增**：`FailThrowException` 配置项，允许控制缓存操作失败时的行为
    * `true`（默认）：记录日志并抛出异常，与 2.0.0 行为一致
    * `false`：记录日志并返回默认值，不抛出异常，提供更灵活的错误处理策略
  * **优化**：所有缓存操作（Get、Set、Remove、GetOrCreate、Exist、Expire等）统一支持 `FailThrowException` 配置
* 2.0.0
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
* 1.4.0
  * **新增**：发布订阅功能支持
    * 支持频道订阅和模式订阅
    * 支持多订阅者管理
    * 支持通过订阅ID精确取消订阅
    * 支持强制取消所有订阅
  * 优化：修复 GetOrCreateAsync 重复调用 GetKey 的问题
  * 优化：改进 GetKey 方法的前缀检查逻辑
* 1.3.2
  * 更新GetOrCreateAsync方法
* 1.3.1
  * 更新异常信息输出
* 1.3.0
  * 更新正式包
* 1.2.0-beta9
  * 引用.Net10正式包
* 1.2.0-beta8
  * 适配.net10
* 1.2.0-beta7
    * 设置不缓存空值的时候问题修复
* 1.2.0-beta6
    * 增加可设置是否存储空字符串或者空集合选项，默认存储
* 1.2.0-beta5
    * 修复GetOrCreateAsync读取不到缓存还存储redis的问题
* 1.2.0-beta4
    * 支持.Net9
    * 增加扩展方法AddRedisCacheStore
* 1.2.0-beta-3
    * 修改方法KeyDeleteInBatchAsync为RemoveMatchKeyAsync
* 1.2.0-beta2
    * 依赖基类包：Azrng.Cache.Core
    * 优化代码
* 1.2.0-beta1
    * 支持netstandard2.1;net6.0;net7.0;net8.0
    * 将公共的缓存接口定义封装
* 1.1.1
    * 修改redis操作管理类
* 1.1.0
    * 更新版本为5.0
* 1.0.0
    * 3.1版本的redis公共库
