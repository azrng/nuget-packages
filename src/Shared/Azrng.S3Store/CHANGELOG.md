# Azrng.S3Store 变更记录

### 1.3.0

- 多次调用 `AddS3Store` 时，各连接使用独立的客户端和配置。没有注册日志服务时也可以解析 `IStore`。
- `ReadOnly` 仅授予匿名下载权限，未定义的访问级别会被拒绝。升级不会自动修改已有桶策略。
- 桶检查和创建支持取消，常规上传、下载和删除不再预先查询桶 ACL。
- 开启自动建桶时，文件和可定位流只在收到 `NoSuchBucket` 后建桶并重试一次。不可定位流保留上传前的桶检查。
- 删除已不存在的桶或对象返回成功。查询未设置策略的桶时返回空字符串。目录查询统一处理路径末尾的斜杠。

### 1.2.0

- 修复 `GetFileUrlAsync` 存在性判断：由 ListObjects 前缀匹配（会命中同前缀兄弟键，如 a.txt.bak 误命中 a.txt）改为 HEAD 精确判断，且少一次往返
- 修复 `UseHttps` 判断：由 `Url.Contains("https")` 子串判断改为 `StartsWith("https://")`，http 地址含 https 字样不再误判
- 修复生命周期：`IAmazonS3`/`IStore` 从 Scoped 改为 Singleton 注册（`AmazonS3Client` 线程安全，避免每请求新建客户端与 HttpClient 导致连接池无法复用）
- 新增上传自定义元数据：`UploadFileAsync` 两个重载增加 `userMetadata` 参数（写入 x-amz-meta-*），`S3ObjectMetadata` 新增 `UserMetadata` 读回（键已去前缀并统一小写）
- 新增预签名响应头覆盖：`GetFileUrlAsync` 增加 `responseContentType`/`responseContentDisposition` 参数（经 ResponseHeaderOverrides 签名下发），支持 INLINE 内联预览 / DOWNLOAD 强制下载与 UTF-8 文件名
- 新增取消传播：`IStore` 全部方法增加 `CancellationToken` 参数并透传到 SDK 调用（桶创建低频管理操作除外，SDK 未提供 ct 重载）
- 新增建桶开关：`S3StoreConfig.AutoCreateBucket`（默认 true 保持历史行为），设为 false 时上传不再隐式建桶，契合「桶由运维管理」的部署契约
- `GetPreSignedUrlRequest.Expires` 由本地时钟改为 `DateTime.UtcNow`（SDK 内部本就转 UTC，此为语义化修正，无行为变化）
- 升级依赖：`AWSSDK.S3` 3.7.101.39 → 4.0.104.8（SDK v4 强制 SigV4 签名；移除的 `DoesS3BucketExistAsync` 已改用 `DoesS3BucketExistV2Async` 统一桶存在性判断；`LastModified` 为 DateTime? 且反序列化即 UTC）
- 注意：`IStore` 接口全部方法签名有变（追加可选参数），自行实现该接口的下游需要补齐实现

### 1.1.0

- 新增 `DoesObjectExistAsync`：单对象 HEAD 存在性查询
- 新增 `GetObjectMetadataAsync`：返回 `S3ObjectMetadata`（Size/ETag/ContentType/LastModified），对象不存在返回 null
- 新增 `DownloadToFileAsync`：下载直接落盘，先写临时文件再原子替换，对象不存在返回 false
- 新增 `ConfigBucketPolicyAsync` 与 `BucketReadAccess`：支持仅公开读（ReadOnly）与公开可读写（ReadWrite）两档匿名策略
- `S3StoreConfig` 新增 `AllowInsecureTls`（默认 true 保持历史行为），显式 false 时启用标准 TLS 证书校验
- 行为修正：`DownLoadFileAsync` 对象不存在改为返回 null（此前会把所有失败统一抛为 `ArgumentNullException`）；网络/权限等真实故障改为原样抛出 SDK 异常（`AmazonServiceException`/`AmazonClientException`），调用方可据此区分「未命中」与「故障」
- 行为修正：`DeleteBucketAsync`/`DeleteFileAsync`/策略配置的成功判定从 HTTP 200 改为 2xx（S3 对 Delete/PutBucketPolicy 成功返回 204 NoContent，此前这些方法成功时也返回 false）
- 注意：`IStore` 接口新增成员，自行实现该接口的下游需要补齐实现
