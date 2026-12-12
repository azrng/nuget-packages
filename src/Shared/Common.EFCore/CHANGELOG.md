# Common.EFCore 变更记录

## 1.9.1

- 修复服务端 Blazor 使用默认上下文工厂时，自动审计无法获取当前会话用户的问题。原有工厂注册方式与生命周期保持不变。

## 1.9.0

- 新增服务端 Blazor 工作单元工厂。隔离模型配置，统一仓储创建和条件删除行为，修复批量操作后的主键读取、分页排序、空更新、SQL 参数异常与事务绑定。

## 1.8.0

- 修复 `UnitOfWork.GetRepository` 仓储缓存跨 Scope 泄漏：缓存从进程级静态字典改为 UnitOfWork 实例级，仓储与 DbContext 生命周期一致（原跨 Scope 会复用已释放的 DbContext 导致 `ObjectDisposedException`）
- 原生 SQL 扩展（`ExecuteSqlCommand`/`ExecuteScalar`/`SqlQueryDataTable` 等）：命令确定性释放；连接仅由本方法打开时才负责关闭，事务中已由 EF 打开的连接不再被重复 Open / 误关闭（原在事务内调用必抛异常）
- 原生 SQL 参数必须为 `DbParameter`，传入原始值时抛出明确的 `ArgumentException` 提示使用参数化查询（行为变更）
- `IUnitOfWork` 与 `IUnitOfWork<TContext>` 注入解析为同一实例
- `IBaseRepository.Add/Update/Delete(entity, submit)` XML 文档明确 `submit: false` 时返回值固定为 1，不代表受影响行数

## 1.7.1

- 使用 `Azrng.Core.Helpers.Snowflake` 替代 `IdHelper` 生成实体 ID
- 移除 `IdHelper` 包依赖，保留 `AddIdHelper` 注册 API 兼容现有调用
- 增加 WorkerId、实体主键和 Provider 注册链路测试

## 1.6.2

- 新增显式事务作用域支持：
    - 添加 `ITransactionScope` 接口，提供更清晰的事务管理方式
    - 新增 `BeginTransactionScope` 和 `BeginTransactionScopeAsync` 方法
    - 支持显式提交和回滚操作
    - 自动资源管理，Dispose 时自动回滚未提交的事务
    - 防止重复提交/回滚的状态检查
    - 完整的日志记录功能
    - 保持向后兼容，原有的 `CommitTransactionAsync` 方法继续可用

## 1.6.1

- 更新说明文档

## 1.6.0

- 新增条件批量更新扩展方法（仅支持 .NET 10+）：
    - `SetPropertyIfTrue` - 当条件为 true 时才设置属性
    - `SetPropertyIfNotNull` - 当值不为 null 时才设置属性
    - `SetPropertyIfNotNullOrWhiteSpace` - 当字符串值不为 null 或空白时才设置属性
    - `SetPropertyIf` - 支持自定义条件的属性设置
    - 支持链式调用，可与普通 `SetProperty` 混合使用

## 1.5.0

- 支持 .NET 10

## 1.4.3

- 修复 `IsUnTimeZoneDateTime` 方法默认值问题

## 1.4.2

- 支持旧版字段命名（creator、modifyer、modify_time）

## 1.4.1

- 更新 `GetListAsync` 方法响应

## 1.4.0

- 调整目录结构

## 1.4.0-beta8

- `IBaseRepository` 支持指定 DbContext

## 1.4.0-beta7

- 机器 ID 使用随机数生成

## 1.4.0-beta6

- 暴露 `GetDatabase` 方法

## 1.4.0-beta5

- 修改更新人字段

## 1.4.0-beta4

- 修复 long 类型时 ID 没有生成的问题

## 1.4.0-beta3

- 增加更多对 `ToPageListAsync` 的扩展

## 1.4.0-beta2

- 移除针对 netstandard2.1 版本的支持

## 1.4.0-beta1

- 支持 .NET 9

## 1.3.2

- 修复 `IUnitOfWork<IEntity>` 在多上下文中保存失败的问题

## 1.3.1

- 移出调用工作单元的时候才添加 `IUnitOfWork`，默认会添加一个 `IUnitOfWork`

## 1.3.0

- 适配 Common.Db.Core 的 0.1.0 版本
- 增加分页扩展 `ToPageListAsync`

## 1.3.0-beta4

- 修改方法 `SetDelete` 为 `SetDeleted`
- 默认设置创建时间的时候使用无时区时间，防止 PostgreSQL 出问题

## 1.3.0-beta3

- 迁移 Common.EfCore 的类到 DBCore 中

## 1.3.0-beta2

- 升级到 .NET 8

## 1.3.0-beta1

- 模型类优化
- 将 PostgreSQL 中列的 `PropertyBuilderExtensions` 迁移到该程序集
- 增加 `BaseRepository` 作为公共的操作，且方法为虚方法
- 移除 `IBaseRepository` 中的同步方法

## 1.2.1

- 查询请求类优化
- `QueryableExtensions` 类更新

## 1.2.0

- `GetPageRequest` 增加一个查询关键字
- 将 `EFCoreExtension` 内容迁移到工作单元下
- 工作单元类需要单独注入，如 `services.AddUnitOfWork<BaseDbContext>()`

## 1.2.0-beta2

- 将创建时间修改时间等改为传入方案，用来应对 PostgreSQL 的时间区分有时区无时区方案

## 1.2.0-beta1

- 升级支持 .NET 7

## 1.1.0-beta3

- 增加分页相关的类
- 去除 common 包的依赖

## 1.1.0-beta2

- 更新因为 Common 包升级导致的问题

## 1.1.0-beta1

- 修改版本支持 .NET 5、.NET 6、.netstandard2.1
- 修改 `OrderBy` 排序方法

## 1.0.6

- 修改 `QueryableExtensions` 扩展，分页支持返回总条数，如果参数错误抛出异常

## 1.0.5

- 修改 `QueryableExtensions` 扩展

## 1.0.4

- 增加默认注入，支持单独使用该库的 model 类 `AddEntityBase`
- 主键 ID 修改类型为 long 类型

## 1.0.3

- 基本的 base 类封装
- `IBaseRepository` 接口编写
- 工作单元封装

## 1.0.0-beta8

- 增加表达式树扩展方法，替换 nuget 包 `System.Linq.Dynamic.Core`

## 1.0.0-beta7

- 增加执行 SQL 扩展
- 增加非追踪

## 1.0.0-beta5

- 更新注册的方法从 `AddEntityBase` 变更为 `AddIdHelper()`

## 1.0.0-beta4

- 支持主键自定义类型
