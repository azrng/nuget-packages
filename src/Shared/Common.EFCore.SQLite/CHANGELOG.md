# Common.EFCore.SQLite 变更记录

## 1.8.0

- 支持服务端 Blazor 工作单元工厂和独立模型配置。修复 .NET 6 自定义上下文批量删除注册及工作单元误提交。

## 1.7.0

* 实体程序集扫描对 `ReflectionTypeLoadException` 兜底，依赖缺失的程序集取可加载类型继续，不再导致启动失败
* 升级 Common.EFCore 1.8.0：修复仓储缓存跨 Scope 泄漏、原生 SQL 命令/连接泄漏与事务内调用失败

## 1.6.3

* 使用 `Azrng.Core.Helpers.Snowflake` 配置 WorkerId 并生成实体 ID

## 1.6.2

* 修复 DbContextOptions 创建时重复创建 ConsoleLoggerProvider 的资源泄漏风险，SQL 日志输出改由宿主应用 Logging 配置控制

## 1.5.0

* 适配Common.EFCore修改

## 1.4.2

* 支持老的creater、modifyer、modify_time

## 1.4.1

* 更新注入问题，释放IServiceProvider

## 1.4.0

* 调整目录

## 1.4.0-beta3

* IBaseRepository支持指定DbContext
* 支持AddDbContextFactory

## 1.4.0-beta2

* 移除针对netstandard2.1版本的支持

## 1.4.0-beta1

* 支持.Net9

## 1.3.0

* 增加PostgreRepository继承自BaseRepository和IBaseRepository
* 增加默认注入IUnitOfWork

## 1.2.0

* 移除工作单元注入

## 1.1.2

* 修复迁移的时候自定义配置未生效问题

## 1.1.1

* 移除Zack.EFCore.Batch.Sqlite_NET6包

## 1.1.0

* 升级包版本，支持.net6、.net7

## 1.1.0-beta2

* 增加非追踪

## 1.0.0-beta3

* 升级包版本，支持.netstandard2.1和.net5以及.net6

## 1.0.0-beta1

* 修改注入方法名称为AddEntityFramework

## 0.0.3

* 更新分页入参

## 0.0.2

* 封装简单方法
