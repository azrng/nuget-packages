# Azrng.SettingConfig

通过 ASP.NET Core 仪表板维护 PostgreSQL 中的业务配置。支持分页检索、编辑、逻辑删除、历史版本还原和按键缓存。NuGet 包名为 `SettingConfig`。

## 安装

```bash
dotnet add package SettingConfig --version 1.5.0
```

## 注册与路由

在宿主配置中提供 `ConnectionStrings:pgsql`，再在 `Program.cs` 中注册。示例使用默认的本地访问策略。

```csharp
using Azrng.SettingConfig;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSettingConfig(options =>
{
    options.DbConnectionString = builder.Configuration.GetConnectionString("pgsql");
    options.DbSchema = "setting";
    options.RoutePrefix = "systemSetting";
    options.ApiRoutePrefix = "/api/setting";
    options.PageTitle = "系统配置管理";
    options.PageDescription = "业务配置";
    options.ConfigCacheTime = 60;
});

var app = builder.Build();
app.UseSettingDashboard();
app.MapControllers();
app.Run();
```

访问 `/systemSetting` 打开页面。`UseSettingDashboard()` 初始化存储并提供页面，`MapControllers()` 映射配置 API。宿主若使用统一结果包装器，请排除配置 API 前缀。

- 内置数据源使用独立的 PostgreSQL 连接。模式名使用字母、数字和下划线，以字母或下划线开头，按 UTF-8 编码最多 63 字节。
- 首次启动、缺少历史表或更新旧触发器时，数据库账号需要相应的建表、索引、函数和触发器权限。已有数据会保留，历史操作人不会追溯修改。
- 默认仅允许回环地址或远端地址与本地地址一致的请求。反向代理部署时应正确配置受信代理和转发头，另行设置明确的访问策略。
- 可以设置 `options.Authorization` 为非空的 `IDashboardAuthorizationFilter` 集合。每个过滤器实现 `bool Authorize(DashboardContext context)`，通过 `context.GetHttpContext()` 读取请求。全部通过才允许访问页面和配置 API。宿主自己的业务控制器需要自行配置授权。
- Basic 认证的 HTTPS 示例见 [扩展包说明](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.SettingConfig.BasicAuthorization/README.md)。

## 业务代码读写

在请求作用域内注入 `Azrng.SettingConfig.Service.IConfigExternalProvideService`。以下示例中的 `config` 为该服务，`AddSettingInfoDto` 位于 `Azrng.SettingConfig.Dto`。

```csharp
await config.AddIfNotExistsAsync(new List<AddSettingInfoDto>
{
    new() { Key = "feature.enabled", Name = "功能开关", Value = "true", Version = "v1" }
});
var enabled = await config.GetConfigAsync<bool>("feature.enabled");
var optional = await config.GetConfigContentAsync("optional", throwError: false);
await config.UpdateConfigContentAsync("feature.enabled", "false");
```

- 配置缺失或内容为空白时默认抛出 `NotFoundException`。指定 `throwError: false` 时，单键读取返回 `null`，批量读取跳过该项，泛型读取返回 `default`。泛型反序列化失败时默认抛出 `ArgumentException`，关闭抛错时返回 `default`。
- 新增时跳过重复键，至少插入一行才返回 `true`。逻辑删除后保留键，不能通过重复新增、编辑或历史还原重新启用。
- 外部更新和管理页面的编辑、删除、还原均在写入成功后使旧缓存失效。默认使用进程内缓存，过期时间以分钟为单位。多实例部署需要共享同一个 `IDistributedCache`，不同业务库应使用独立的缓存命名空间。

## 业务校验与扩展

实现 `Azrng.SettingConfig.Interface.IConnectInterface`，将注册方法改为 `AddSettingConfig<MyConnectInterface>(...)`。回调仅应用于管理服务，直接调用外部读写服务不会触发这些回调。

| 管理操作 | 提交前 | 成功后 |
| --- | --- | --- |
| 编辑 | `ItemValidate` 接收拟保存的值和说明 | `EditSuccessHandle` |
| 删除 | `ItemValidate` 接收当前配置的实际 ID、值和说明 | `DeleteSuccessHandle` |
| 还原 | 无 | `EditSuccessHandle` |

校验返回 `(false, "原因")` 会阻止操作。现有校验参数没有操作类型，不能通过 `ConfigId == 0` 判断删除。成功回调失败不会回滚已完成的写入。

其他数据库可实现 `IDataSourceProvider` 并按作用域注册，启动时调用 `InitAsync()`。内置 PostgreSQL 集成测试读取专用测试库连接串 `AZRNG_SETTINGCONFIG_PG_CONN`，未设置时跳过。测试会创建并释放独立的随机模式。

## 版本

1.5.0 增加业务回调与泛型注册。[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.SettingConfig/CHANGELOG.md)

本分支尚未发布的修复涵盖管理 API 授权、缓存一致性、删除校验、筛选总数、初始化和页面数据绑定。以上用法说明包含这些修复。
