# Common.HttpClients

> 基于 Microsoft.Extensions.Http.Resilience 和 Polly 的 HTTP 客户端库，所有方法返回 `IHttpResult<T>` 结构化结果

## 主要特性

- 所有请求方法返回 `IHttpResult<T>`，包含 `IsSuccess`、`Data`、`ErrorMessage`、`StatusCode`、`RawBody` 等结构化信息；失败统一返回失败结果，需要抛异常可调 `EnsureSuccess()`
- **统一请求签名**：查询参数与请求头收拢到 `HttpSendOptions`，所有动词方法参数顺序一致，告别"GET 的 query 在第 2 位、POST 的 query 在第 3 位"的记忆负担
- **多值请求头 `HttpHeaders`**：单值用索引器直接赋字符串，多值用 `Add` 追加，支持多个 `Accept`/`Set-Cookie` 等同名头
- **可配置 JSON 命名策略**：`JsonNamingPolicy` 支持 CamelCase / PascalCase / SnakeCaseLower / None，适配不同后端字段约定（默认 CamelCase）
- **大小写不敏感响应匹配**：响应 JSON 属性名默认忽略大小写，可通过 `PropertyNameCaseInsensitive` 关闭
- 支持通过匿名对象、`IDictionary<string, string>`、`NameValueCollection` 自动构建 URL 查询参数
- 内置文件下载方法 `DownloadFileAsync`
- `CreateBearerHeaders` 辅助方法自动构造 Bearer Token 头
- 智能日志记录和审计（包含请求前后日志）
- 完整的 Polly 弹性策略（降级、并发限制、重试、熔断器、超时）
- 分布式追踪支持（X-Trace-Id 自动传播）
- 可扩展的日志脱敏（支持自定义敏感头和字段）

## 安装

```bash
dotnet add package Common.HttpClients --version 4.3.0
```

## 项目结构

```text
Common.HttpClients/
├── Abstractions/        # 接口与抽象类型（IHttpHelper、IHttpResult、HttpClientOptions、HttpSendOptions、HttpHeaders 等）
├── Client/              # IHttpHelper 默认实现（HttpClientHelper、HttpHelperFactory、HttpResult）
├── Extensions/          # DI 扩展（AddHttpClientService）、HttpHelperExtensions（CreateBearerHeaders / EnsureSuccess）
├── Internal/            # 内部常量（HTTP 头名称、请求选项键）
├── Logging/             # 审计日志处理器与默认脱敏器
└── Utils/               # JSON 序列化、查询字符串构建等工具
```

> 所有类型统一位于 `Common.HttpClients` 命名空间，文件夹仅用于按职责组织源码。

## 快速开始

### 1. 注册服务

```csharp
// 使用默认配置
services.AddHttpClientService();

// 或自定义配置
services.AddHttpClientService(options =>
{
    options.AuditLog = true;                        // 启用审计日志
    options.EnableLogRedaction = true;              // 启用日志脱敏
    options.Timeout = 30;                            // 超时时间（秒）
    options.MaxRetryAttempts = 3;                    // 最大重试次数
    options.RetryDelaySeconds = 1;                   // 重试基础延迟（秒）
    options.ConcurrencyLimit = 100;                  // 并发限制
    options.JsonNamingPolicy = JsonNamingPolicyType.CamelCase; // JSON 命名策略（默认 CamelCase）
    options.PropertyNameCaseInsensitive = true;      // 响应属性名匹配忽略大小写（默认 true）
});
```

### 命名客户端与 IHttpHelperFactory（多服务 / 多 BaseAddress）

需要同时对接多个服务端、或为不同服务配置不同弹性策略时，使用命名重载按名注册：

```csharp
services.AddHttpClientService("user-api", options =>
{
    options.BaseAddress = "https://user.example.com/";
});

services.AddHttpClientService("order-api", options =>
{
    options.BaseAddress = "https://order.example.com/";
    options.Timeout = 10;
    options.MaxRetryAttempts = 5;
});
```

注入 `IHttpHelperFactory`，按名取出对应的 `IHttpHelper`：

```csharp
public class MyService(IHttpHelperFactory factory)
{
    private readonly IHttpHelper _userApi = factory.CreateClient("user-api");
    private readonly IHttpHelper _orderApi = factory.CreateClient("order-api");

    public async Task RunAsync()
    {
        var user = await _userApi.GetAsync<User>("api/users/1");
        var order = await _orderApi.GetAsync<Order>("api/orders/1");
    }
}
```

> 注：命名重载 `AddHttpClientService(name, configure)` 仅注册命名客户端；若需要默认的 `IHttpHelper`（构造函数直接注入），使用无 name 的 `AddHttpClientService(options)` 或 `AddHttpClientService()` 重载，它们内部注册指向 `"default"` 的 `IHttpHelper`。

### 2. 使用 HTTP 客户端

```csharp
public class MyService
{
    private readonly IHttpHelper _httpHelper;

    public MyService(IHttpHelper httpHelper)
    {
        _httpHelper = httpHelper;
    }

    public async Task GetUserAsync()
    {
        var result = await _httpHelper.GetAsync<User>("https://api.example.com/users/1");

        if (result.IsSuccess)
        {
            var user = result.Data;
            Console.WriteLine($"Status: {result.StatusCode}");
        }
        else
        {
            Console.WriteLine($"Error: {result.ErrorMessage}");
            Console.WriteLine($"Status: {result.StatusCode}");
        }
    }
}
```

## HttpSendOptions

所有动词方法的查询参数与请求头都收拢到 `HttpSendOptions`，统一了参数顺序：

```csharp
public sealed class HttpSendOptions
{
    public object? Query { get; set; }   // 查询参数（匿名对象 / IDictionary / NameValueCollection）
    public HttpHeaders? Headers { get; set; } // 请求头（支持同名多值，覆盖客户端默认头）
    public bool? EnableRetry { get; set; } // 本次请求是否启用重试；null 跟随客户端全局配置
}
```

```csharp
var result = await _httpHelper.GetAsync<User>("https://api.example.com/users",
    new HttpSendOptions
    {
        Query = new { page = 1, pageSize = 20 },
        Headers = HttpHelperExtensions.CreateBearerHeaders("your-token")
    });
```

### 调用点级关闭重试（非幂等场景）

客户端默认开启重试（`MaxRetryAttempts = 3`）。token 换发、委托授权等非幂等端点重试会放大请求，可在调用点单独关闭，不影响同一客户端上的其他幂等调用：

```csharp
var token = await _httpHelper.PostFormUrlEncodedAsync<TokenResponse>("https://sso.example.com/oauth/token", form,
    new HttpSendOptions { EnableRetry = false });
```

## IHttpResult\<T\> 返回值

所有请求方法返回 `IHttpResult<T>`，提供结构化的响应信息：

```csharp
public interface IHttpResult<T>
{
    bool IsSuccess { get; }           // 请求是否成功
    T? Data { get; }                  // 反序列化后的响应数据
    string? ErrorMessage { get; }     // 错误信息（失败时）
    HttpStatusCode StatusCode { get; } // HTTP 状态码
    string? RawBody { get; }          // 原始响应体
    bool IsFallbackResponse { get; }  // 是否为 Polly 降级响应
}
```

### 判断请求结果

```csharp
var result = await _httpHelper.GetAsync<User>(url);

// 方式1：直接判断
if (result.IsSuccess) { var user = result.Data; }

// 方式2：检查状态码
if (result.StatusCode == HttpStatusCode.NotFound) { /* 处理 404 */ }

// 方式3：需要失败即抛异常的调用风格 —— 显式调用 EnsureSuccess()
var user = (await _httpHelper.GetAsync<User>(url)).EnsureSuccess().Data;

// 方式4：区分降级响应
if (!result.IsSuccess && result.IsFallbackResponse) { /* Polly 降级响应（503） */ }
```

## 请求方法

### GET 请求

```csharp
var result = await _httpHelper.GetAsync<User>("https://api.example.com/users/1");
var result = await _httpHelper.GetAsync<string>("https://api.example.com/users/1"); // 返回原始响应体
var result = await _httpHelper.GetStreamAsync("https://api.example.com/files/1");    // 文件流
```

### 查询参数

URL 含有 `#` 片段时，`Query` 会追加到片段之前，并保留已有查询参数。例如 `get?type=a#page` 追加 `n=42` 后得到 `get?type=a&n=42#page`。

通过 `HttpSendOptions.Query` 自动构建 URL 查询字符串，支持匿名对象、`IDictionary<string, string>`、`NameValueCollection`：

```csharp
var result = await _httpHelper.GetAsync<List<User>>(
    "https://api.example.com/users",
    new HttpSendOptions { Query = new { page = 1, pageSize = 20, keyword = "test" } });
// => https://api.example.com/users?page=1&pageSize=20&keyword=test

// 集合参数自动展开
var result = await _httpHelper.GetAsync<string>(
    "https://api.example.com/filter",
    new HttpSendOptions { Query = new { ids = new[] { 1, 2, 3 } } });
// => https://api.example.com/filter?ids=1&ids=2&ids=3
```

### POST 请求

```csharp
var result = await _httpHelper.PostAsync<User>("https://api.example.com/users", new { name = "张三", age = 25 });
var result = await _httpHelper.PostAsync<string>("https://api.example.com/users", "{\"raw\":\"json\"}"); // 原样发送
```

### POST 表单

**x-www-form-urlencoded**（OAuth token 端点、标准 HTML 表单）——键值对重载 `PostFormDataAsync` 与显式命名的 `PostFormUrlEncodedAsync` 等价：

```csharp
var data = new Dictionary<string, string> { ["username"] = "admin", ["password"] = "123456" };
var result = await _httpHelper.PostFormDataAsync<LoginResponse>("https://api.example.com/login", data);
// 等价显式写法（推荐，Content-Type 一目了然）
var result = await _httpHelper.PostFormUrlEncodedAsync<LoginResponse>("https://api.example.com/login", data);
```

**multipart/form-data**（文件上传）：

```csharp
// 上传单个文件
using var stream = File.OpenRead("photo.jpg");
var result = await _httpHelper.PostFormDataAsync<UploadResponse>(
    "https://api.example.com/upload", "file", stream, "photo.jpg");

// 多文件/混合参数
using var form = new MultipartFormDataContent();
form.Add(new ByteArrayContent(fileBytes), "file", "document.pdf");
var result = await _httpHelper.PostFormDataAsync<UploadResponse>("https://api.example.com/upload", form);
```

### 压缩响应

`AddHttpClientService` 创建的默认处理器会协商并自动解压 `Content-Encoding: gzip` 和 `Content-Encoding: br`。JSON、`RawBody`、流、文件下载和 `SendAsync` 都读取解压后的内容。仅设置 `Content-Type: application/gzip` 的压缩文件保持原始字节。

需要保留服务端发送的压缩字节时，可以为独立的命名客户端指定处理器。调用方自行提供的 `HttpClient` 或主处理器沿用自身的解压设置。

```csharp
services.AddHttpClientService("raw", _ => { })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AutomaticDecompression = System.Net.DecompressionMethods.None
    });
```

### 流式读取大响应体

`GetStreamAsync` / `PostStreamAsync` 在响应头到达即返回，响应体以流交给调用方按需读取，不整体缓冲进内存（适合审计分页拉取等大响应体场景）；流释放时自动释放底层响应：

```csharp
// GET 流式
var result = await _httpHelper.GetStreamAsync("https://api.example.com/audits/export");
// POST 流式（分页游标、过滤条件放请求体）
var result = await _httpHelper.PostStreamAsync("https://api.example.com/audits/search", new { cursor = 2, size = 100 });

if (result.IsSuccess)
{
    await using var stream = result.Data!;
    using var reader = new StreamReader(stream);
    // 按行 / 按块处理，避免整页载入内存
}
```

### PUT / PATCH / DELETE

```csharp
var result = await _httpHelper.PutAsync<User>("https://api.example.com/users/1", updatedUser);
var result = await _httpHelper.PatchAsync<User>("https://api.example.com/users/1", new { name = "李四" });
var result = await _httpHelper.DeleteAsync<DeleteResponse>("https://api.example.com/users/1");
var result = await _httpHelper.DeleteAsync<string>("https://api.example.com/users/1"); // 原始响应体
// 携带请求体（批量删除、注明原因等场景）
var result = await _httpHelper.DeleteAsync<DeleteResponse>("https://api.example.com/users", new { ids = new[] { 1, 2 } });
```

### 文件下载

```csharp
var result = await _httpHelper.DownloadFileAsync(
    "https://api.example.com/files/report.pdf", @"C:\Downloads\report.pdf");
// 下载失败时自动清理不完整的文件
```

每次下载在目标目录独占创建随机命名的临时文件，写入完成后再替换目标文件。并发下载到同一路径时，最后一次成功替换的内容生效。取消或传输中断时只清理本次创建的临时文件。本地路径、权限和磁盘写入错误仍抛出相应异常。

### SOAP 请求

```csharp
var result = await _httpHelper.PostSoapAsync<SoapResponse>("https://api.example.com/soap", xml);
```

### Send（底层逃生舱口）

```csharp
using var request = new HttpRequestMessage(HttpMethod.Get, url);
request.Headers.Add("X-Custom", "value");
HttpResponseMessage response = await _httpHelper.SendAsync(request); // 返回原始响应，自行处理
```

## 请求头（HttpHeaders）

有请求体时，`HttpSendOptions.Headers` 中的 `Content-Type` 以首个值替换默认媒体类型。`multipart/form-data` 的 `boundary` 由实际请求体决定。

通过 `HttpSendOptions.Headers`（类型 `HttpHeaders`）传递请求头。单值用索引器直接赋字符串，多值用 `Add` 追加：

```csharp
// 单值
var result = await _httpHelper.GetAsync<User>(url, new HttpSendOptions
{
    Headers = new HttpHeaders
    {
        ["X-Trace-Id"] = "custom-trace-id",
        ["Accept-Language"] = "zh-CN"
    }
});

// 同名多值（如多个 Accept）
var headers = new HttpHeaders { ["Authorization"] = "Bearer xxx" };
headers.Add("Accept", "application/json");
headers.Add("Accept", "text/plain");
// 或一次多值：headers.Add("Accept", new[] { "application/json", "text/plain" });

var result = await _httpHelper.GetAsync<User>(url, new HttpSendOptions { Headers = headers });
```

## 认证

认证统一通过 `HttpSendOptions.Headers` 传递：

```csharp
// Bearer Token（CreateBearerHeaders 返回 HttpHeaders）
var result = await _httpHelper.GetAsync<User>(url,
    new HttpSendOptions { Headers = HttpHelperExtensions.CreateBearerHeaders("your-token-here") });

// API Key
var result = await _httpHelper.GetAsync<User>(url,
    new HttpSendOptions { Headers = new HttpHeaders { ["X-Api-Key"] = "your-api-key" } });

// Basic Auth
var basic = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("user:pass"));
var result = await _httpHelper.GetAsync<User>(url,
    new HttpSendOptions { Headers = new HttpHeaders { ["Authorization"] = basic } });
```

### CreateBearerHeaders

`HttpHelperExtensions.CreateBearerHeaders(token)` 自动补全 `"Bearer "` 前缀，返回可直接传入 `HttpSendOptions.Headers` 的 `HttpHeaders`：

```csharp
var headers = HttpHelperExtensions.CreateBearerHeaders("your-token-here");
// => Headers["Authorization"] = "Bearer your-token-here"（已带前缀不重复添加）

var result = await _httpHelper.GetAsync<User>(url, new HttpSendOptions { Headers = headers });
```

## 配置选项 HttpClientOptions

| 属性 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `BaseAddress` | string? | null | 基础地址，请求 URL 为相对路径时自动拼接 |
| `DefaultHeaders` | HttpHeaders? | null | 每个请求自动携带的默认请求头（per-request Headers 优先覆盖）；支持同名多值 |
| `UserAgent` | string? | null | 自定义 User-Agent |
| `AuditLog` | bool | true | 是否启用审计日志 |
| `EnableLogRedaction` | bool | true | 是否启用日志脱敏 |
| `JsonNamingPolicy` | JsonNamingPolicyType | CamelCase | JSON 命名策略：CamelCase / PascalCase / SnakeCaseLower / None |
| `Timeout` | int | 100 | 总超时（秒），覆盖整条重试链；范围：1-3600 |
| `ConcurrencyLimit` | int | 100 | 并发限制，范围：0-10000；`0` 表示禁用限制 |
| `MaxRetryAttempts` | int | 3 | 最大重试次数，范围：0-10 |
| `RetryDelaySeconds` | int | 1 | 重试基础延迟（秒），指数退避，范围：1-300 |
| `MaxRequestBodyLength` | int | 4096 | 请求体日志最大输出长度，≥0。0 表示不限制 |
| `MaxOutputResponseLength` | int | 4096 | 响应体日志最大输出长度，≥0。0 表示不限制 |
| `IgnoreUntrustedCertificate` | bool | false | 是否忽略不安全的SSL证书，仅建议开发/测试环境使用 |
| `RetryOnUnauthorized` | bool | false | 401未授权错误时是否重试 |
| `PropertyNameCaseInsensitive` | bool | true | 响应 JSON 属性名匹配是否忽略大小写 |
| `AdditionalSensitiveHeaders` | ICollection\<string\> | 空 | 额外需要脱敏的请求头 |
| `AdditionalSensitiveFields` | ICollection\<string\> | 空 | 额外需要脱敏的字段名 |

> 以上取值范围由内置的 `HttpClientOptionsValidator` 在启动时校验，超出范围会导致 options 校验失败。

### 内置默认脱敏清单

启用日志脱敏（`EnableLogRedaction = true`，默认开启）时，默认脱敏器会自动遮蔽以下内容：

- 默认敏感请求头：`Authorization`、`Proxy-Authorization`、`Cookie`、`Set-Cookie`、`X-Api-Key`、`Api-Key`、`X-Auth-Token`
- 默认敏感字段（JSON key 与 `key=value` 文本）：`password`、`passwd`、`pwd`、`secret`、`token`、`access_token`、`refresh_token`、`client_secret`、`api_key`、`api-key`
- Bearer Token 值（形如 `Bearer xxx` 的字符串）

可通过 `AdditionalSensitiveHeaders` / `AdditionalSensitiveFields` 追加，或注册自定义 `IHttpLogRedactor` 完全替换脱敏逻辑。

## 异常处理

返回 `IHttpResult<T>` 的方法将非 2xx 响应和 JSON 解析失败表示为失败结果。需要抛异常时可调用 `EnsureSuccess()`。

- 总超时、熔断、并发队列已满或传输中断时，返回 `IsSuccess=false`、`IsFallbackResponse=true` 的 503 降级结果。服务端实际返回的 503 保留原始内容。
- 调用方主动取消时抛出 `OperationCanceledException`。
- `GetStreamAsync` 和 `PostStreamAsync` 成功交付流后，由调用方为后续 `ReadAsync` 传入取消令牌、处理读取异常并释放流。

```csharp
var result = await _httpHelper.GetAsync<User>(url);
if (!result.IsSuccess)
{
    _logger.LogWarning("请求失败: {StatusCode} - {Error}", result.StatusCode, result.ErrorMessage);
    return;
}
var user = result.Data;

// 或失败即抛异常：
var user = (await _httpHelper.GetAsync<User>(url)).EnsureSuccess().Data;
```

## JSON 序列化

请求体序列化与响应反序列化统一基于 `System.Text.Json`：

- 默认 `CamelCase` 命名策略，可通过 `HttpClientOptions.JsonNamingPolicy` 切换为 `PascalCase` / `SnakeCaseLower` / `None`
- 响应 JSON 属性名默认忽略大小写，可通过 `HttpClientOptions.PropertyNameCaseInsensitive = false` 关闭
- 启用 `UnsafeRelaxedJsonEscaping`（中文等非 ASCII 字符不转义）
- 反序列化额外启用 `JsonStringEnumConverter`（枚举以字符串形式处理）
- 容忍注释与尾随逗号

> 命名策略在 net6/7 上通过内置自定义 `JsonNamingPolicy` 子类实现（PascalCase / SnakeCaseLower），net8+ 行为一致。

## 弹性策略

本库使用 Polly 实现了完整的弹性策略链，按以下顺序执行（从外层到内层）：

1. **降级处理（Fallback）** - 所有策略失败时返回 503 降级响应（`IsFallbackResponse = true`）
2. **总超时（Timeout）** - 覆盖整条重试链的总耗时上限
3. **并发限制（Concurrency Limiter）** - 限制同时进行的 HTTP 请求数量（`ConcurrencyLimit = 0` 时跳过）
4. **熔断器（Circuit Breaker）** - 错误率达到阈值时暂时停止请求
5. **重试策略（Retry）** - 自动重试 5xx、408、超时等失败请求；调用点可通过 `HttpSendOptions.EnableRetry = false` 单独关闭（非幂等场景）

> 一次请求共用一个 `Timeout` 时间预算，覆盖排队、重试、审计读取、普通响应体读取及文件下载。流式接口成功返回后，调用方自行控制后续读取时间。
> 全局默认 `MaxRetryAttempts = 3` 对所有请求生效；token 换发等非幂等端点建议在调用点设置 `EnableRetry = false`，或为该服务单独注册客户端并配置 `MaxRetryAttempts = 0`。

## 日志

### 跳过请求日志

```csharp
var result = await _httpHelper.PostAsync<string>(url, data,
    new HttpSendOptions { Headers = new HttpHeaders { ["X-Skip-Logger"] = "" } });
```

通过设置 `X-Skip-Logger` 或 `X-Logger` 值为 `none`/`skip` 跳过日志。

### 自定义日志脱敏

```csharp
public sealed class CustomHttpLogRedactor : IHttpLogRedactor
{
    public string RedactContent(string content) => content;
    public IDictionary<string, string> RedactHeaders(IDictionary<string, string>? headers) => headers ?? new Dictionary<string, string>();
}

services.AddSingleton<IHttpLogRedactor, CustomHttpLogRedactor>();
services.AddHttpClientService();
```

## 目标框架

支持 .NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0

## 版本更新记录

### 4.3.0

- 默认处理器自动协商并解压 Gzip 和 Brotli 响应。需要保留压缩字节时，可为命名客户端关闭自动解压。
- 总超时覆盖响应体读取和文件下载。调用方主动取消时抛出 `OperationCanceledException`，返回流的异步读取支持单独取消。
- 熔断、并发队列已满、传输中断和响应解压失败时返回带降级标记的 503。服务端实际返回的错误响应保留原始状态码和内容。
- 下载使用独立临时文件，避免同路径并发下载时覆盖或误删其他任务的文件。
- 查询参数追加到 URL 片段之前。`Content-Type` 覆盖默认值，multipart 上传保留实际分隔符。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Common.HttpClients/CHANGELOG.md)

## 迁移总览（2.x → 3.0 → 4.0）

| 版本 | 关键变化 | 调用方迁移要点 |
|------|----------|----------------|
| 2.x → 3.0 | 返回值 `T` → `IHttpResult<T>`；`bearerToken` 参数移除 | `if (user != null)` → `if (result.IsSuccess)`；认证改用 `headers` |
| 3.0 → 3.1.0 | （误发）`HttpSendOptions` 统一签名；删 `FailThrowException`；删非泛型 string 版；删 `HttpRequestEnum`；请求头改 `HttpHeaders`；新增 `JsonNamingPolicy` | query/headers 收进 `HttpSendOptions`；非泛型 `GetAsync()` → `GetAsync<string>()`；`FailThrowException=true` → `EnsureSuccess()`；`SendAsync(HttpRequestEnum,…)` → `SendAsync(HttpRequestMessage)`；`new Dictionary<string,string>` headers → `new HttpHeaders` |
| 3.1.0 → 4.0.0 | 仅依赖变化（移除 AspNetCore 共享框架强依赖），API 一致 | 无需代码改动 |

### 从 3.x 迁移到 4.0

```csharp
// 3.x —— query / headers 是分散的位置参数或命名参数
var result = await _httpHelper.GetAsync<User>(url, queryParameters: new { page = 1 }, headers: bearHeaders);
var s = await _httpHelper.GetAsync(url);
await _httpHelper.SendAsync(HttpRequestEnum.Post, url, content);
options.FailThrowException = true;

// 4.0 —— query / headers 收拢到 HttpSendOptions，字符串用 <string>，枚举版删除
var result = await _httpHelper.GetAsync<User>(url,
    new HttpSendOptions { Query = new { page = 1 }, Headers = bearHeaders /* HttpHeaders */ });
var s = await _httpHelper.GetAsync<string>(url);
using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
var resp = await _httpHelper.SendAsync(req);
var user = (await _httpHelper.GetAsync<User>(url)).EnsureSuccess().Data; // 失败即抛异常改用 EnsureSuccess()
```

### 从 2.x 迁移到 3.0

```csharp
// 2.x - 直接返回 T，失败时为 null
var user = await _httpHelper.GetAsync<User>(url, bearerToken: "xxx");
if (user != null) { ... }

// 3.0 - 返回 IHttpResult<T>
var result = await _httpHelper.GetAsync<User>(url, headers: new Dictionary<string, string> { ["Authorization"] = "Bearer xxx" });
if (result.IsSuccess) { var user = result.Data; }
```
