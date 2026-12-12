# Common.HttpClients 变更记录

## 4.3.0

- 默认处理器自动协商并解压 Gzip 和 Brotli 响应。需要保留压缩字节时，可为命名客户端关闭自动解压。
- 总超时覆盖响应体读取和文件下载。调用方主动取消时抛出 `OperationCanceledException`，返回流的异步读取支持单独取消。
- 熔断、并发队列已满、传输中断和响应解压失败时返回带降级标记的 503。服务端实际返回的错误响应保留原始状态码和内容。
- 下载使用独立临时文件，避免同路径并发下载时覆盖或误删其他任务的文件。
- 查询参数追加到 URL 片段之前。`Content-Type` 覆盖默认值，multipart 上传保留实际分隔符。

## 4.2.0

- **[新增]** `IHttpHelper.PostFormUrlEncodedAsync`：`application/x-www-form-urlencoded` 表单的显式命名方法（与 `PostFormDataAsync` 键值对重载等价），OAuth token 端点等标准表单场景不再与 multipart 语义混淆
- **[新增]** `IHttpHelper.PostStreamAsync`：POST + 流式读取响应体（响应头到达即返回，响应体不整体缓冲），补齐 `GetStreamAsync` 覆盖不了的 POST 分页拉取场景
- **[新增]** `HttpSendOptions.EnableRetry`：调用点级重试开关（默认 null 跟随客户端全局配置），token 换发等非幂等端点可按请求关闭重试而不影响同一客户端上的幂等调用
- **[修复]** 修正三个 `PostFormDataAsync` 重载的 XML 注释，逐个标明实际 Content-Type（键值对重载为 x-www-form-urlencoded，文件与 MultipartFormDataContent 重载为 multipart/form-data）

## 4.1.0

- **[新增]** `HttpClientOptions.PropertyNameCaseInsensitive` 配置项，默认忽略响应 JSON 属性名大小写，可按 HTTP 客户端实例关闭

## 4.0.0

- **[变更]** 移除对 `Microsoft.AspNetCore.App` 共享框架的强依赖（`FrameworkReference`），改为引用轻量的 `Microsoft.AspNetCore.Http` 包：Worker Service / 控制台宿主无需再安装 ASP.NET Core 共享框架；Web 宿主下类型由共享框架统一接管，行为不变
- **[修复]** `IHttpHelper` 内部改为每次请求从 `IHttpClientFactory` 现取 `HttpClient`：此前缓存的客户端会绕过工厂的 handler 轮换，长驻服务无法感知 DNS / 证书变更；`JsonNamingPolicy`、`BaseAddress` 等配置热更新同步即时生效
- **[修复]** 响应体反序列化失败（非法 JSON / 与 T 不匹配）不再抛出 `JsonException`，统一返回 `IHttpResult(IsSuccess=false)`，`ErrorMessage` 为解析错误信息
- **[修复]** `DownloadFileAsync` 改为先写临时文件（`<目标路径>.downloading`）再整体替换：下载失败不再误删目标路径已有的文件
- **[修复]** 查询参数中 `DateTime` / `DateTimeOffset` 的格式化改用 `InvariantCulture`，服务器区域设置不再影响生成的 URL
- **[说明]** 本版本 API 与 3.1.0 完全一致：下列破坏性变更此前已随 3.1.0 误发（发布时版本号与 README 未同步），4.0.0 为正式版本号收敛，从 3.1.0 升级无需任何代码改动
- **[破坏性变更]** 统一所有动词方法签名：查询参数与请求头收拢到新增的 `HttpSendOptions`（`Query` / `Headers`），所有方法参数顺序一致
- **[破坏性变更]** 删除 `FailThrowException` 开关与"失败抛异常 / 返回结果"双错误模型：失败统一返回 `IHttpResult(IsSuccess=false)`；需要抛异常显式调用新增的 `EnsureSuccess()` 扩展方法
- **[破坏性变更]** 删除所有非泛型 `string` 版方法，统一用泛型版（返回字符串用 `GetAsync<string>()` 等）
- **[破坏性变更]** 删除 `HttpRequestEnum` 与 `SendAsync(HttpRequestEnum, …)` 重载；保留 `SendAsync(HttpRequestMessage)` 底层逃生舱口
- **[破坏性变更]** 请求头类型改为 `HttpHeaders`：`HttpSendOptions.Headers` / `HttpClientOptions.DefaultHeaders` / `CreateBearerHeaders` 返回值均改为 `HttpHeaders`，支持同名多值（单值用索引器，多值用 `Add`）
- **[新增]** `HttpHeaders` 多值请求头集合类型，单值场景不啰嗦、多值场景原生支持
- **[新增]** `HttpClientOptions.JsonNamingPolicy` 配置项（CamelCase / PascalCase / SnakeCaseLower / None），适配不同后端字段约定
- **[变更]** Polly Fallback 异常路径统一兜底为 503 降级响应（不再按 `FailThrowException` 分叉）

## 3.1.0

- 本版本为版本号误标发布：实际已包含原计划 4.0.0 的全部破坏性变更（统一 `HttpSendOptions` 签名、删除 `FailThrowException`、删除非泛型 string 版方法、删除 `HttpRequestEnum`、`HttpHeaders` 多值请求头、`JsonNamingPolicy`），且包内 README 误写为 `--version 4.0.0` 安装示例
- 同时包含：`DeleteAsync(url, data)` 带请求体重载、`DefaultHttpLogRedactor` 脱敏性能优化
- 该版本 API 与 4.0.0 一致，可直接升级到 4.0.0（4.0.0 额外移除了共享框架强依赖）

## 3.0.1

- **[修复]** 移除 `ServiceCollectionExtensions` 中多余的 `TryAddTransient<LoggingHandler>()` 死注册

## 3.0.0

- **[破坏性变更]** 所有方法返回 `IHttpResult<T>` 包装结果，不再返回 `T`（失败时为 null）
- **[破坏性变更]** 移除 `bearerToken` 参数，认证统一通过 `headers` 传递
- 新增 `queryParameters` 参数、`DownloadFileAsync`、`IHttpResult<T>`、命名客户端与 `IHttpHelperFactory`
