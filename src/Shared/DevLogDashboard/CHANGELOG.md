# DevLogDashboard 变更记录

## 1.2.0

- 新增短期票据登录。宿主可通过 `IDevLogDashboardTicketService` 创建登录地址或票据，有效期内允许重复、并发登录。
- 支持独立启用票据认证或与 Basic 并用。票据会话通过 Bearer 请求头访问 API，不依赖 Cookie。刷新时优先恢复已有会话，浏览器禁用存储时仅在当前页面有效。

## 1.1.0

- 支持通过 `embed=true` 在已有页面中嵌入日志面板。使用 `showLogo` 控制图标和品牌名，使用 `headerColor` 设置顶栏颜色或透明背景。无参数时保持独立页面原有样式。
- 修复访问面板根路径时省略末尾斜杠导致重定向丢失查询参数的问题。

## 1.0.0

- 后台写入失败时保留原批次并优先重试，连续失败 3 次后记录未确认条数并跳过该批。停机时优先刷新未确认的日志。自定义存储应按 `LogEntry.Id` 去重。
- 隔离写入器和自定义存储的诊断日志，避免循环入队。队列中的尾批无需等待下一个轮询周期。
- 修复 `AddDevLogDashboard<TLogStore>()` 无参调用的重载歧义。使用泛型注册内置内存存储时也会应用 `MaxLogCount`。
- 修复请求 ID 与时间、级别组合筛选，以及乱序写入和大页码下的分页问题。缩短查询期间持有读锁的时间，每次查询只解析一次关键词条件。
- 请求结束和异常日志遵守 `MinLogLevel`。修复结构化属性查询、空耗时展示，以及含引号的日志和请求 ID 导致快捷搜索或追踪详情失效的问题。

## 1.0.0-preview.5

- **认证配置简化**
  - 移除 `AuthorizationFilter` 与外部认证方案依赖，统一改为内置 Basic 认证配置
  - `BasicAuthentication` 支持直接配置 `UserName`、`Password` 和 `Realm`
  - 未配置 `BasicAuthentication` 时保持匿名访问，配置后返回标准 Basic Challenge

- **后台批量写入**
  - 新增后台日志队列，日志自动批量写入，不阻塞业务线程
  - 添加 `BatchSize`、`PollInterval` 和 `ShutdownFlushTimeout` 配置选项
  - 移除 `UseBackgroundQueue` 选项，默认开启批量写入
  - 简化 `ILogStore` 接口，统一为异步批量写入
  - 修复日志排序问题，默认时间倒序显示

- **存储可扩展性**
  - 新增 `ILogStore` 接口，支持自定义存储实现
  - 添加 `InitializeAsync` 方法支持存储初始化（如数据库表创建）
  - 提供泛型重载 `AddDevLogDashboard<TLogStore>()` 支持依赖注入
  - 提供工厂函数重载支持复杂构造场景
  - 简化接口，移除 `Count` 和 `Clear` 方法
  - 移除 `IgnoredMethods` 配置选项

## 1.0.0-preview.4

- **界面优化**
  - 日志级别下拉列表改为使用正确的日志级别名称（Trace、Debug、Information、Warning、Error、Critical）
  - 日志级别标签固定宽度显示，保持视觉对齐
  - 移除日志级别后的红点指示器
  - 快捷时间选择优化为：最近 1 分钟、最近 30 分钟、最近 1 小时、最近 12 小时
  - 使用服务器时间同步日期范围，避免客户端时间不准确问题
  - 优化空状态显示图标
  - 改进标签页和模态框的 ARIA 无障碍属性
  - 替换 Emoji 为 SVG 图标，提升视觉效果一致性

## 1.0.0-preview.3

- **修复跳过自身请求逻辑**
  - 改进路径匹配逻辑，支持 `PathBase` 场景
  - 在日志记录器中添加请求过滤，避免记录仪表板自身的 API 请求
  - 支持按 HTTP 方法和路径进行双重过滤
  - 路径匹配改为不区分大小写

## 1.0.0-preview.2

- 修复记录日志重复问题
- 修复 Traces 标签页下点击刷新、搜索、清空按钮时调用错误 API 的问题

## 1.0.0-preview.1

- 初始版本发布
- 支持基础日志记录和查看功能
- 支持请求追踪
- 支持结构化日志
- 支持 HTTP 上下文信息捕获
