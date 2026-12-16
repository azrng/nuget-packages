# Azrng.S3Store

这是一个基于 AWS S3 协议的对象存储封装库，支持兼容 S3 协议的各种对象存储服务，如 AWS S3、MinIO、阿里云 OSS、腾讯云 COS 等。

## 功能特性

- 支持兼容 S3 协议的各种对象存储服务
- 简化的 API 接口，易于使用
- 支持桶（Bucket）管理操作
- 支持文件上传、下载、删除、对象存在性与元数据查询等操作
- 支持下载直接落盘（临时文件原子替换）
- 支持预签名 URL 生成
- 支持桶策略配置
- 支持 HTTPS 连接
- 支持多框架：.NET 6.0 / 7.0 / 8.0 / 10.0

## 安装

通过 NuGet 安装:

```
Install-Package Azrng.S3Store -Version 1.3.0
```

或通过 .NET CLI:

```
dotnet add package Azrng.S3Store --version 1.3.0
```

## 使用方法

### 注册服务

在 Program.cs 中选择一种方式注册服务。未配置日志时，存储组件使用空日志实现。

```csharp
// 方式一：使用连接字符串
services.AddS3Store("http://ACCESS_KEY:SECRET_KEY@SERVER_ADDRESS:PORT");

// 方式二：使用配置委托
services.AddS3Store(options =>
{
    options.Url = "http://localhost:9000";
    options.AccessKey = "admin";
    options.SecretKey = "password";
});
```

### 使用多个连接

每次调用 `AddS3Store` 都注册一组独立的客户端和配置。构造函数注入 `IEnumerable<IStore>` 时，按注册顺序取得各个连接。只注入 `IStore` 时，默认使用最后注册的连接。

```csharp
services.AddS3Store(primaryConnectionString);
services.AddS3Store(archiveConnectionString);

public class ArchiveService
{
    private readonly IStore _primary;
    private readonly IStore _archive;

    public ArchiveService(IEnumerable<IStore> stores)
    {
        var connections = stores.ToArray();
        _primary = connections[0];
        _archive = connections[1];
    }
}
```

### 在服务中使用

注入 [IStore](IStore.cs) 接口并在代码中使用：

```csharp
public class FileService
{
    private readonly IStore _store;

    public FileService(IStore store)
    {
        _store = store;
    }

    // 上传文件
    public async Task<bool> UploadFileAsync(string bucketName, string fileName, string filePath)
    {
        return await _store.UploadFileAsync(bucketName, fileName, filePath);
    }

    // 下载文件
    public async Task<Stream?> DownloadFileAsync(string bucketName, string fileName)
    {
        return await _store.DownLoadFileAsync(bucketName, fileName);
    }

    // 获取文件预签名 URL
    public async Task<string> GetFileUrlAsync(string bucketName, string fileName)
    {
        return await _store.GetFileUrlAsync(bucketName, fileName);
    }

    // 删除文件
    public async Task<bool> DeleteFileAsync(string bucketName, string fileName)
    {
        return await _store.DeleteFileAsync(bucketName, fileName);
    }

    // 创建桶
    public async Task<bool> CreateBucketAsync(string bucketName)
    {
        return await _store.CreateBucketIfNotExistsAsync(bucketName);
    }

    // 删除桶
    public async Task<bool> DeleteBucketAsync(string bucketName)
    {
        return await _store.DeleteBucketAsync(bucketName);
    }
}
```

## 配置选项

### S3StoreConfig

[S3StoreConfig](S3StoreConfig.cs) 类提供了以下配置选项：

- `Url`: S3 服务地址
- `AccessKey`: 访问密钥
- `SecretKey`: 密钥
- `AllowInsecureTls`: 使用 https 时是否接受不受信任的 TLS 证书，默认 `true`（保持历史行为）；生产环境使用受信证书时建议显式设为 `false` 启用标准证书校验
- `AutoCreateBucket` 默认为 `true`。文件和可定位流直接上传，只有服务端明确返回 `NoSuchBucket` 才建桶并重试一次。不可定位流不能重放，因此在上传前检查桶。桶由运维统一管理时设为 `false`，缺桶时直接传播异常。

### GlobalConfig

[GlobalConfig](GlobalConfig.cs) 类提供了以下配置选项：

- `UseHttps`: 是否使用 HTTPS 连接
- `AutoCreateBucket`: 是否自动建桶（由 `S3StoreConfig.AutoCreateBucket` 传入）

### 桶策略与对象操作

- `ConfigBucketPolicyAsync(bucketName, BucketReadAccess.ReadOnly)` 只授予匿名 `s3:GetObject`，下载者需要知道对象键。未定义的访问级别会抛出 `ArgumentOutOfRangeException`。
- 更新包不会自动修改已有桶。需要收紧旧策略时，先核对原有授权。调用策略配置方法会替换整个桶策略。
- `GetBucketPolicyAsync` 在桶不存在或未设置策略时返回空字符串。权限和服务错误会抛出异常。
- `CheckBucketFolderExistAsync` 将 `docs` 和 `docs/` 都按 `docs/` 前缀查询。删除桶或对象时，目标已经不存在也视为成功。
- 所有异步方法支持取消。传入已取消的令牌时不会发起存储请求，取消不会撤销服务端已经完成的写入。

## 适用场景

- 需要与兼容 S3 协议的对象存储服务交互的应用
- 需要简化对象存储操作的项目
- 微服务架构中需要文件存储功能的服务
- 需要支持多种对象存储后端的应用

## 注意事项

1. 确保配置正确的访问密钥和密钥
2. 确保 S3 服务地址正确且可访问
3. 根据实际需求设置合适的过期时间
4. 在生产环境中建议使用 HTTPS 连接
5. 注意桶和文件名的命名规范
6. 大文件操作时注意内存使用情况
7. 使用 https 且证书不受信任时默认接受所有证书（`AllowInsecureTls = true` 保持历史行为），生产环境使用受信证书时建议显式关闭
8. `ConfigBucketReadAndWritePolicyAsync` 会让任何人可读取、覆盖、删除桶内对象，公开下载类桶请改用 `ConfigBucketPolicyAsync(bucketName, BucketReadAccess.ReadOnly)`
9. 每个连接的 `IStore` 和 `IAmazonS3` 均为单例，由依赖注入容器管理生命周期
10. 上传自定义元数据键名 S3 会统一转小写（读回时为小写键）；预签名 URL 对不存在的对象返回空字符串

## 变更记录

### 1.3.0

- 多次调用 `AddS3Store` 时，各连接使用独立的客户端和配置。没有注册日志服务时也可以解析 `IStore`。
- `ReadOnly` 仅授予匿名下载权限，未定义的访问级别会被拒绝。升级不会自动修改已有桶策略。
- 桶检查和创建支持取消，常规上传、下载和删除不再预先查询桶 ACL。修复并发删除、目录末尾斜杠和未设置桶策略时的返回值。

完整版本历史见 [CHANGELOG.md](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.S3Store/CHANGELOG.md)。

## 支持的对象存储服务

该库支持所有兼容 S3 协议的对象存储服务，包括但不限于：

- AWS S3
- MinIO
- 阿里云 OSS
- 腾讯云 COS
- 华为云 OBS
- 七牛云 Kodo
