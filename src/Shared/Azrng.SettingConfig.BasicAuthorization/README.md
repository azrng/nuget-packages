# Azrng.SettingConfig.BasicAuthorization

为 SettingConfig 管理页面和配置 API 提供 HTTP Basic 认证。所有已配置用户具有相同的访问权限。若需要只读访问或角色区分，请增加业务授权策略。

## 安装

```bash
dotnet add package Azrng.SettingConfig.BasicAuthorization --version 1.3.0
```

该项目引用主包 [SettingConfig](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.SettingConfig/README.md)。使用本分支的修复时请同时构建两个项目。

## 接入

通过宿主的安全配置源提供 `ConnectionStrings:pgsql` 和 `SettingConfig:AdminPassword`。示例宿主 `ApiSettingConfig` 未设置密码时保留本地访问策略。以下示例要求提供密码。

```csharp
using Azrng.SettingConfig;
using Azrng.SettingConfig.BasicAuthorization;

var builder = WebApplication.CreateBuilder(args);
var password = builder.Configuration["SettingConfig:AdminPassword"];
if (string.IsNullOrWhiteSpace(password))
    throw new InvalidOperationException("请配置管理密码");

builder.Services.AddSettingConfig(options =>
{
    options.DbConnectionString = builder.Configuration.GetConnectionString("pgsql");
    options.Authorization = new[]
    {
        new BasicAuthAuthorizationFilter(new BasicAuthAuthorizationFilterOptions
        {
            RequireSsl = true,
            SslRedirect = true,
            LoginCaseSensitive = true,
            Users = new[] { new BasicAuthAuthorizationUser { Login = "admin", PasswordClear = password } }
        })
    };
});

var app = builder.Build();
app.UseSettingDashboard();
app.MapControllers();
app.Run();
```

通过 HTTPS 访问 `/systemSetting`。启用反向代理时，请在进入配置中心前正确处理受信代理转发的协议、主机和路径前缀。

## 选项与行为

| 选项 | 默认值 | 行为 |
| --- | --- | --- |
| `RequireSsl` | `true` | 要求 HTTPS |
| `SslRedirect` | `true` | HTTP 请求重定向到 HTTPS 的 443 端口。使用其他端口时可在宿主统一处理跳转 |
| `LoginCaseSensitive` | `true` | 登录名按序号区分大小写 |
| `Users` | 空集合 | 未配置用户时没有账号能通过验证 |

- `PasswordClear` 仅用于赋值。设置后使用 PBKDF2-HMAC-SHA256 生成带随机盐的密码摘要。`Password` 包含 16 字节盐和 32 字节摘要。
- 认证失败返回 401 和 Basic 质询。认证成功后，已验证账号用于配置历史审计，不替换宿主的登录身份。日志由宿主的日志服务提供。
- 组合多个过滤器时使用 `IDashboardAuthorizationFilter[]`，所有过滤器均需通过。自定义过滤器实现 `bool Authorize(DashboardContext context)`，可调用 `context.GetHttpContext()` 获取当前请求。

## 版本

1.3.0 适配主包的管理界面。[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.SettingConfig.BasicAuthorization/CHANGELOG.md)

本分支尚未发布的修复涵盖配置 API 授权、HTTPS 重定向、日志接入和操作人记录。以上说明包含这些修复。
