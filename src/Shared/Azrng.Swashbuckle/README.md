# Azrng.Swashbuckle

这是一个基于 Swashbuckle.AspNetCore 的扩展库，提供了更加便捷的方式来配置和使用 Swagger 文档功能。

## 功能特性

- 简化 Swagger 配置流程
- 自动加载 XML 注释文档
- 内置 JWT 认证支持
- **内置文件上传支持 (IFormFile/IFormFileCollection)**
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 9.0 / 10.0
- 默认优化的 UI 设置
- 支持开发环境控制

## 安装

通过 NuGet 安装:

```
Install-Package Azrng.Swashbuckle
```

或通过 .NET CLI:

```
dotnet add package Azrng.Swashbuckle
```

## 使用方法

### 基本配置

在 `Program.cs` 中注册服务并启用中间件。以下调用适用于该包的 `net6.0`–`net10.0` 目标框架：

```csharp
using Azrng.Swashbuckle;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddDefaultSwaggerGen(title: "订单 API");

var app = builder.Build();
app.UseDefaultSwagger(onlyDevelopmentEnabled: true);
app.MapControllers();
app.Run();
```

`onlyDevelopmentEnabled: true` 时，仅当 `ASPNETCORE_ENVIRONMENT=Development` 启用 Swagger；默认值为 `false`，即所有环境均注册 Swagger 中间件。生产部署应显式选择是否开放。

自定义 UI `action` 会替代内置 UI 配置，而不是在默认值上追加。传入后需自行设置文档端点：

```csharp
app.UseDefaultSwagger(action: ui =>
{
    ui.SwaggerEndpoint("/swagger/v1/swagger.json", "订单 API v1");
});
```

`setupAction` 用于调整 SwaggerOptions（文档序列化等管道选项），与上面替代默认配置的 `action` 是两个不同参数：

```csharp
app.UseDefaultSwagger(
    onlyDevelopmentEnabled: true,
    setupAction: swaggerOptions =>
    {
        // 自定义 Swagger 选项
    });
```

### 高级配置

#### 启用 JWT 认证

```csharp
services.AddDefaultSwaggerGen(showJwtToken: true);
```

#### 自定义 API 信息

```csharp
services.AddDefaultSwaggerGen(apiInfo: new OpenApiInfo
{
    Title = "我的 API",
    Version = "v1",
    Description = "这是我的 API 描述",
    Contact = new OpenApiContact
    {
        Name = "联系人姓名",
        Email = "contact@example.com"
    }
});
```

#### XML 注释支持

该库会扫描 `AppDomain.CurrentDomain.BaseDirectory` 下所有 `*.xml` 文件并加入 SwaggerGen。要显示消费项目的控制器注释，请在消费项目中启用 XML 文档生成：

```xml
<PropertyGroup>
  <GenerateDocumentationFile>true</GenerateDocumentationFile>
</PropertyGroup>
```

#### 文件上传支持

该库内置了对文件上传的支持，可以直接使用 `IFormFile` 或 `IFormFileCollection` 参数：

```csharp
[HttpPost("upload")]
public IActionResult UploadFile([FromForm] IFormFile file)
{
    // 处理文件上传
    return Ok(new { fileName = file.FileName, size = file.Length });
}

[HttpPost("upload-multiple")]
public IActionResult UploadFiles([FromForm] IFormFileCollection files)
{
    // 处理多个文件上传
    return Ok(new { count = files.Count });
}

[HttpPost("upload-with-data")]
public IActionResult UploadWithData([FromForm] IFormFile file, [FromForm] string description)
{
    // 处理文件上传和其他表单数据
    return Ok(new { fileName = file.FileName, description });
}
```

Swagger UI 会自动显示文件上传界面，无需额外配置。

### 参数说明

#### AddDefaultSwaggerGen 方法参数

- 便捷重载：`AddDefaultSwaggerGen(Action<SwaggerGenOptions>? action = null, string? title = null, bool showJwtToken = false)`。省略 `title` 时使用 `SwaggerAPI`。
- `OpenApiInfo` 重载：`AddDefaultSwaggerGen(OpenApiInfo apiInfo, Action<SwaggerGenOptions>? action = null, bool showJwtToken = false)`。
- `showJwtToken` 默认为 `false`；设为 `true` 会注册 Bearer 安全定义并添加全局安全要求，OpenAPI 会将所有操作标记为需要认证。仅在确实所有端点都需认证时启用。

#### UseDefaultSwagger 方法参数

- `onlyDevelopmentEnabled`: 默认为 `false`；为 `true` 时依据 `ASPNETCORE_ENVIRONMENT` 是否为 `Development` 决定是否启用。
- `setupAction`: 自定义 SwaggerOptions 配置委托。
- `action`: 自定义 SwaggerUIOptions 配置委托；提供后内置 UI 配置不再应用，须自行设置 `SwaggerEndpoint`。

#### 默认行为速查

| 配置 | 默认行为 | 接入影响 |
| --- | --- | --- |
| Swagger JSON | `/swagger/v1/swagger.json` | 代理或路径基址改变时需检查端点 URL |
| Swagger UI | `/`（根路径） | 不带路由前缀；使用结果包装过滤器时可忽略 `/swagger` |
| UI 展开方式 | `DocExpansion.List` | 展开接口列表，不展开每个接口的完整详情 |
| 源码仓库 | `RepositoryUrl` 项目元数据 | 文档页链接到 `src/Shared/Azrng.Swashbuckle` 目录 |
| 环境限制 | `onlyDevelopmentEnabled = false` | 默认所有环境都启用 Swagger 中间件 |
| JWT 声明 | `showJwtToken = false` | 开启后为整个文档添加全局安全要求 |
| XML 注释 | 扫描应用基目录下所有 `*.xml` | 消费项目需生成 XML 文档；同目录其他 XML 也会被加入 |

## 版本更新记录

* 0.5.0
  * 新增文件上传支持 (IFormFile/IFormFileCollection)
  * 修复 `UseDefaultSwagger(onlyDevelopmentEnabled: true)` 在 `ASPNETCORE_ENVIRONMENT` 未设置时抛出 NullReferenceException 的问题（环境变量缺失时视为非开发环境，直接跳过 Swagger）
* 0.4.0
  * 更新Jwt授权操作
* 0.3.0
  * 增加对.Net10的支持
* 0.2.1
  * 移除WebApplication的扩展方法UseDefaultSwagger，改为IApplicationBuilder的扩展方法
* 0.2.0
    * 增加对.Net9的支持
* 0.1.0
    * 可扩展性增强
* 0.0.1
    * 基本操作

