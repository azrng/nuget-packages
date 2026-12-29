# DevLogDashboard

**DevLogDashboard** 是一个面向 .NET 开发者的轻量级日志查看 NuGet 包，专为 API 项目在开发调试阶段提供便捷的日志面板界面。

## 特点

- **零配置**: 默认使用内存存储，无需数据库等外部依赖，开箱即用
- **可扩展存储**: 支持通过实现 `ILogStore` 接口自定义存储方案（如 PostgreSQL、Redis、文件等）
- **后台批量写入**: 默认使用后台队列批量写入日志，不阻塞业务线程，性能更优
- **实时查看**: 开发调试阶段快速查看日志
- **请求追踪**: 通过 RequestId 查看完整请求链路
- **结构化日志**: 支持记录和查看结构化数据
- **HTTP 上下文捕获**: 自动记录 RequestId、ConnectionId、RequestPath、RequestMethod、ResponseStatusCode 等请求信息
- **时间倒序显示**: 日志默认按时间倒序显示，最新的日志在前

## 快速开始

### 1. 安装 NuGet 包

```bash
dotnet add package Azrng.DevLogDashboard --version 1.2.0
```

### 2. 配置服务

在 `Program.cs` 中添加：

```csharp
using Azrng.DevLogDashboard.Extensions;

var builder = WebApplication.CreateBuilder(args);

// 添加 DevLogDashboard 服务（默认使用内存存储）
builder.Services.AddDevLogDashboard(options =>
{
    options.EndpointPath = "/dev-logs";      // 仪表板访问路径
    options.MaxLogCount = 10000;             // 后台队列容量与内置内存存储上限
    options.ApplicationName = "MyApi";       // 应用名称
    options.ApplicationVersion = "1.0.0";    // 应用版本
});

var app = builder.Build();

// 使用 DevLogDashboard（推荐仅在开发环境使用）
if (app.Environment.IsDevelopment())
{
    app.UseDevLogDashboard();
}

app.Run();
```

### 3. 使用日志

```csharp
[ApiController]
[Route("api/[controller]")]
public class ValuesController : ControllerBase
{
    private readonly ILogger<ValuesController> _logger;

    public ValuesController(ILogger<ValuesController> logger)
    {
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Get()
    {
        // 普通日志
        _logger.LogInformation("获取数据列表");

        // 结构化日志
        var data = new { Id = 1, Name = "Test" };
        _logger.LogInformation("返回数据：{@Data}", data);

        return Ok(new[] { "value1", "value2" });
    }

    [HttpGet("error")]
    public IActionResult Error()
    {
        try
        {
            throw new InvalidOperationException("测试错误");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "发生异常");
            return StatusCode(500);
        }
    }
}
```

### 4. 访问仪表板

启动应用后访问：`http://localhost:{port}/dev-logs`

### 5. 嵌入已有页面（可选）

在有明确高度的容器中使用 iframe。内嵌模式去掉外围留白、边框和阴影，保留日志列表、请求追踪、筛选和刷新。独立打开 `/dev-logs/` 仍使用原来的布局。

```html
<iframe title="系统日志" src="/dev-logs/?embed=true"
        style="display: block; width: 100%; height: 100%; border: 0"></iframe>
```

| URL 参数 | 可选值 | 默认行为 |
| --- | --- | --- |
| `embed` | `true`、`false` | 默认 `false`，设为 `true` 时使用内嵌布局 |
| `showLogo` | `true`、`false` | 独立模式显示图标和品牌名，内嵌模式隐藏 |
| `headerColor` | 六位十六进制颜色（不带 `#`）或 `transparent` | 独立模式为 `142436`，内嵌模式为 `ffffff` |

例如 `/dev-logs/?embed=true&showLogo=true&headerColor=1677ff` 会在内嵌时保留品牌并使用蓝色顶栏。顶栏文字和图标随底色调整，透明顶栏使用深色文字，适合浅色背景。无效参数按各自的默认值处理。参数仅影响显示，不改变访问权限。

## 配置选项

### 基础配置

| 选项 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `EndpointPath` | string | `/dev-logs` | 仪表板访问路径 |
| `MaxLogCount` | int | 10000 | 后台队列容量，同时控制内置内存存储的保留条数 |
| `OnlyLogErrors` | bool | false | 启用后只记录 Warning 及以上级别，同时遵守 `MinLogLevel` |
| `MinLogLevel` | LogLevel | Trace | 应用日志、请求结束和异常日志的最低级别 |
| `BasicAuthentication` | DevLogDashboardBasicAuthenticationOptions | null | 配置后启用内置 Basic 认证 |
| `TicketAuthentication` | DevLogDashboardTicketAuthenticationOptions | null | 配置后支持 HTTPS 票据登录，两种认证都未配置时允许匿名访问 |
| `ApplicationName` | string | - | 应用名称 |
| `ApplicationVersion` | string | - | 应用版本 |
| `IgnoredPaths` | ICollection<string> | [/health, /healthz, /ready, /metrics, /dev-logs, /favicon.ico] | 忽略的路径 |

### BasicAuthentication 配置

| 选项 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `UserName` | string | 空 | Basic 认证用户名 |
| `Password` | string | 空 | Basic 认证密码 |
| `Realm` | string | `DevLogDashboard` | 未认证时返回的 Basic realm |

### 后台写入配置

以下配置通过 `AddDevLogDashboard<TLogStore>(configureOptions, configureBackgroundOptions)` 重载设置：

| 选项 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `BatchSize` | int | 100 | 每次批量写入的日志条数 |
| `PollInterval` | TimeSpan | 1 秒 | 初始化或写入失败、队列返回空批次后的等待间隔 |
| `ShutdownFlushTimeout` | TimeSpan | 5 秒 | 应用停止时允许 flush 剩余日志的最长时间 |

内置队列为空时会等待新日志，有日志时立即取出，每批最多写入 `BatchSize` 条。写入器及其调用的存储实现产生的诊断日志由宿主的其他日志提供程序处理，避免循环写入面板。

### 写入失败与停机

- 写入失败时，后台任务保留原批次，等待 `PollInterval` 后优先重试。连续失败 3 次会向宿主记录未确认条数并跳过该批，避免后续日志一直被阻塞。
- 停机取消正在进行的写入时，先在 `ShutdownFlushTimeout` 内重试未确认的批次，再刷新队列。存储实现需要响应取消令牌。
- 同一批次可能多次到达存储。自定义存储应按 `LogEntry.Id` 去重，全部成功才返回，失败时抛出异常。写入器无法判断一次失败前已有多少条落库。
- 队列在内存中，满时淘汰最早的待写日志。进程退出、刷新超时或持续写入失败都可能丢失日志。面板适合开发调试，不保证持久投递。

## 高级用法

### 只记录错误日志

```csharp
builder.Services.AddDevLogDashboard(options =>
{
    options.OnlyLogErrors = true;  // 只记录 Warning 及以上级别的日志
});
```

### 配置日志级别过滤

```csharp
builder.Services.AddDevLogDashboard(options =>
{
    options.MinLogLevel = LogLevel.Information;  // 只记录 Information 及以上级别的日志
});
```

### 忽略特定路径

```csharp
builder.Services.AddDevLogDashboard(options =>
{
    options.IgnoredPaths.Add("/health");
    options.IgnoredPaths.Add("/metrics");
});
```

### 配置 Basic 访问认证

```csharp
builder.Services.AddDevLogDashboard(options =>
{
    options.BasicAuthentication = new DevLogDashboardBasicAuthenticationOptions
    {
        UserName = "admin",
        Password = "123456",
        Realm = "DevLogDashboard"
    };
});
```

### 短期票据登录

适用于从管理后台打开面板或嵌入 iframe。在**运行面板的应用**启用认证，调用方无需持有面板的加密密钥。

```csharp
using Azrng.DevLogDashboard.Authentication;
using Azrng.DevLogDashboard.Extensions;

builder.Services.AddDevLogDashboard(options =>
{
    options.TicketAuthentication = new()
    {
        TicketLifetime = TimeSpan.FromMinutes(1),
        SessionLifetime = TimeSpan.FromHours(2)
    };
});
```

沿用快速开始中的 `app.UseDevLogDashboard()`。两个有效期必须大于零，使用 `options.TicketAuthentication = new();` 即采用上述默认值。票据有效期内可多次、并发登录，每次成功登录都产生独立的固定期限会话，票据到期不影响已有会话。

#### 同应用打开面板

仅启用票据后才可注入 `IDevLogDashboardTicketService`。先由宿主验证用户的查看权限，再调用 `CreateLoginUrl()`。下面的 POST 示例假定宿主已配置认证和 `DashboardAccess` 授权策略，使用 Cookie 授权的宿主还应启用防伪验证。

```csharp
app.MapPost("/dashboard/login", (HttpContext context, IDevLogDashboardTicketService tickets) =>
{
    context.Response.Headers["Cache-Control"] = "no-store";
    return Results.Text(context.Request.PathBase + tickets.CreateLoginUrl());
}).RequireAuthorization("DashboardAccess");
```

返回的地址形如 `/dev-logs/?ticket=...`。前端可直接打开，或追加 `&embed=true` 作为 iframe 地址。`CreateLoginUrl()` 使用已配置的 `EndpointPath`，宿主负责补充外部路径前缀。

#### 跨应用打开面板

1. 目标服务在受保护的 POST 接口中调用 `tickets.CreateTicket()`，以纯文本返回票据并设置 `Cache-Control: no-store`。包本身不发布签发接口。
2. 管理后台校验当前用户对目标服务的访问权限，再通过 HTTPS 使用服务身份调用该接口。服务凭据只放在后台。
3. 后台使用预先配置的目标站点与面板路径拼接 `/dev-logs/?ticket=...` 并交给浏览器打开。前端只拿短期链接。面板在 iframe 内请求自己的同源 API，不依赖第三方 Cookie。父页面若重新设置 iframe 的原始地址，需确保票据仍有效或重新获取。

可运行示例见 [HttpTestApi](https://github.com/azrng/nuget-packages/blob/master/src/Services/HttpTestApi/Program.cs)。开发环境下，通过用户机密 `Dashboard:SigningAccessKey` 或环境变量 `Dashboard__SigningAccessKey` 设置高强度随机访问密钥后，使用 HTTPS 启动。受信后台以 `Authorization: Bearer <访问密钥>` 调用 `POST /dashboard/login` 获取相对地址，或调用 `POST /dashboard/login?format=ticket` 获取票据。未设置密钥时示例不注册签发接口，示例面板保持匿名。

#### 认证与部署边界

- 仅在面板根路径的 HTTPS GET 请求上兑换票据。成功后返回禁止缓存的 HTML，前端读取会话令牌，从地址栏移除票据，保留展示参数并加上 `resume=1`。反向代理终止 TLS 时，需在面板中间件之前正确处理可信代理转发的协议和路径前缀。
- 显式传入空、重复、无效或过期票据时返回 401。直接打开无票据的面板时仍要求 Basic，未配置 Basic 则返回 401。票据模式下 CSS、JS 和 `?resume=1` 恢复页允许匿名加载，不含任何日志或有效凭据。所有日志 API 均需有效会话或已配置的 Basic 认证。
- 面板从内存读取令牌，通过 `Authorization: Bearer` 请求 API。浏览器允许时按面板路径写入 `sessionStorage`，在同一标签页刷新已清理地址的面板时可恢复。存储被禁用或写入失败时仍能使用当前页面，刷新后需要新登录链接。会话过期时请从管理后台重新打开面板。
- 会话令牌可被同源脚本读取，应仅在受信任的站点部署，避免加载不受信任的脚本。反向代理需将 Authorization 头转发给面板。
- 任何持有票据的人都能在有效期内登录。禁止记录完整登录链接、签发响应、登录页面响应体和认证头。请在接入前过滤网关、宿主请求日志及监控中的查询字符串，清理地址栏无法清除首次请求的日志。
- 票据和会话使用 ASP.NET Core Data Protection 分别保护。多实例部署需共享受保护的密钥环，保持相同的应用标识、面板路径和系统时间。无服务端票据存储，不支持单独撤销已签发的票据。

## 自定义存储实现

DevLogDashboard 支持通过实现 `ILogStore` 接口来扩展存储方案。

### ILogStore 接口

```csharp
public interface ILogStore
{
    /// <summary>
    /// 初始化存储（例如创建数据库表、索引等）
    /// </summary>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 批量写入，按日志 ID 去重，失败时抛出异常
    /// </summary>
    ValueTask AddBatchAsync(IEnumerable<LogEntry> entries, CancellationToken cancellationToken = default);

    /// <summary>
    /// 查询日志（支持分页、过滤、排序）
    /// </summary>
    Task<PageResult<LogEntry>> QueryAsync(LogQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// 根据 RequestId 获取日志列表（用于请求追踪）
    /// </summary>
    Task<List<LogEntry>> GetByRequestIdAsync(string requestId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 获取追踪汇总列表（用于请求分析）
    /// </summary>
    Task<List<TraceLogSummary>> GetTraceSummariesAsync(DateTime? startTime, DateTime? endTime, CancellationToken cancellationToken = default);
}
```

### 方式一：使用泛型重载（支持依赖注入）

如果你的 `ILogStore` 实现的构造函数支持依赖注入：

```csharp
// 自定义实现
public class PgSqlLogStore : ILogStore
{
    public PgSqlLogStore(IConfiguration configuration, ILogger<PgSqlLogStore> logger)
    {
        // 从 DI 获取依赖
    }

    // 实现所有 ILogStore 方法...
}

// 注册使用
builder.Services.AddDevLogDashboard<PgSqlLogStore>(options =>
{
    options.EndpointPath = "/dev-logs";
    options.ApplicationName = "MyApi";
    options.ApplicationVersion = "1.0.0";
});
```

### 方式二：使用工厂函数（复杂场景）

如果需要手动构造 `ILogStore` 实例：

```csharp
builder.Services.AddDevLogDashboard(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();

    var connectionString = config.GetConnectionString("LogConnection")
        ?? throw new InvalidOperationException("缺少 LogConnection 连接字符串");

    var logger = loggerFactory.CreateLogger<MyDatabaseLogStore>();
    return new MyDatabaseLogStore(connectionString, logger);
}, options =>
{
    options.EndpointPath = "/dev-logs";
    options.ApplicationName = "MyApi";
});
```

### PostgreSQL 批量写入示例

下面的片段演示重试时如何避免重复插入。宿主需引用 Npgsql，通过配置提供 `_connectionString`，并在 `InitializeAsync` 中确保 `dev_logs.id` 为主键或有唯一约束。示例仅展示写入所需的四个字段，其他字段和查询方法按业务需要实现。

```csharp
public async ValueTask AddBatchAsync(IEnumerable<LogEntry> entries, CancellationToken cancellationToken = default)
{
    await using var conn = new NpgsqlConnection(_connectionString);
    await conn.OpenAsync(cancellationToken);
    await using var transaction = await conn.BeginTransactionAsync(cancellationToken);

    const string sql = @"
        INSERT INTO dev_logs (id, timestamp, level, message)
        VALUES (@id, @timestamp, @level, @message)
        ON CONFLICT (id) DO NOTHING";

    foreach (var entry in entries)
    {
        await using var cmd = new NpgsqlCommand(sql, conn, transaction);
        cmd.Parameters.AddWithValue("id", entry.Id);
        cmd.Parameters.AddWithValue("timestamp", entry.Timestamp);
        cmd.Parameters.AddWithValue("level", entry.Level.ToString());
        cmd.Parameters.AddWithValue("message", entry.Message);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    await transaction.CommitAsync(cancellationToken);
}
```

写入器会在第一次写入前调用 `InitializeAsync`，初始化失败后按 `PollInterval` 重试。请确保初始化可重复执行。

## 搜索语法

仪表板支持强大的搜索语法：

- **精准查询**: `message="获取人员列表"`
- **模糊查询**: `message like "超时"`
- **字段查询**: `RequestId = "0HNJ2POQECAU1"`
- **级别查询**: `level = "ERROR"`
- **组合查询**: `level = "ERROR" and message like "超时"`
- **多条件组合**: `level = "ERROR" or level = "WARNING"`

### 支持搜索的字段

| 字段 | 说明 |
|------|------|
| `message` | 日志消息 |
| `level` | 日志级别 |
| `requestId` | 请求 ID |
| `requestPath` | 请求路径 |
| `requestMethod` | 请求方法 |
| `source` | 日志来源 |
| `exception` | 异常信息 |
| `application` | 应用名称 |

内存存储还支持按结构化属性搜索，例如 `correlationId = "abc-123"`。查询会优先匹配原始属性名，未命中时忽略大小写查找。

### 快捷搜索

展开日志后，点击字段旁的 **✓**，即可搜索该字段值相同的日志。

## 界面功能

### 日志列表

- 点击刷新或按 `Ctrl+R` 重新加载当前列表
- 按级别筛选（支持级别范围筛选，选择某个级别后显示该级别及更高级别的日志）
- 时间倒序显示（最新的在前）
- 快选最近 1 分钟、30 分钟、1 小时或 12 小时，也可以在「时间范围」中自定义起止时间
- 展开查看详情和堆栈跟踪
- 查看完整的 HTTP 请求上下文信息

### 请求追踪

- 按 RequestId 聚合显示请求链路，沿用日志列表的时间范围，关键词和日志级别仅用于日志列表
- 查看完整请求生命周期
- 分析请求耗时
- 快速定位包含错误的请求

## 日志级别说明

日志级别从低到高依次为：

| 级别 | 说明 |
|------|------|
| Trace | 最详细的日志信息 |
| Debug | 调试信息 |
| Information | 一般信息 |
| Warning | 警告信息 |
| Error | 错误信息 |
| Critical | 严重错误 |

**级别筛选逻辑**: 选择某个级别后，将显示该级别及更高级别的所有日志。例如选择 `Warning`，将显示 `Warning`、`Error`、`Critical` 级别的日志。

## 注意事项

1. **仅用于开发环境**: 本产品设计用于开发调试，生产环境请使用专业的日志系统（如 ELK、Seq 等）
2. **内存限制**: 使用 `InMemoryLogStore` 时，默认最大存储 10000 条日志，超出后自动清理最旧的日志
3. **后台批量写入**: 日志默认通过后台队列批量写入，不阻塞业务线程，日志写入可能有轻微延迟
4. **线程安全**: `InMemoryLogStore` 使用 ReaderWriterLockSlim 保证多线程并发安全
5. **授权安全**: 默认允许匿名访问；如需保护仪表板，请配置 `BasicAuthentication` 或 `TicketAuthentication`
6. **自定义存储**: 使用自定义存储实现时，请确保 `InitializeAsync` 方法幂等性，避免重复初始化
7. **时间倒序**: 日志列表默认按时间倒序显示（最新的在前）

## 当前版本

### 1.2.0

- 新增短期票据登录。宿主可通过 `IDevLogDashboardTicketService` 创建登录地址或票据，有效期内允许重复、并发登录。
- 支持独立启用票据认证或与 Basic 并用。票据会话通过 Bearer 请求头访问 API，不依赖 Cookie。刷新时优先恢复已有会话，浏览器禁用存储时仅在当前页面有效。

查看[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/DevLogDashboard/CHANGELOG.md)。

## 依赖

- Microsoft.AspNetCore.App (FrameworkReference)

## License

MIT

## 参考项目

- [LogDashboard](https://github.com/logdashboard/LogDashboard)
- [MiniProfiler](https://github.com/MiniProfiler/dotnet)
