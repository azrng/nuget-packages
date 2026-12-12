# Common.EFCore.MySQL 变更记录

## 1.9.0

- 支持服务端 Blazor 工作单元工厂和独立模型配置。修复 .NET 6 批处理依赖、条件删除和原生 SQL 事务绑定。

## 1.8.0

* `ServerVersion.AutoDetect` 移到注册 lambda 外仅执行一次，消除每次创建 DbContext 的一次额外数据库探测往返
* 实体程序集扫描对 `ReflectionTypeLoadException` 兜底，依赖缺失的程序集取可加载类型继续，不再导致启动失败
* 升级 Common.EFCore 1.8.0：修复仓储缓存跨 Scope 泄漏、原生 SQL 命令/连接泄漏与事务内调用失败

## 1.7.1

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

* 优化注入服务逻辑

## 1.1.0

* 升级支持.Net7
* 修复迁移的时候自定义配置未生效问题

## 1.1.0-beta5

* 增加非追踪

## 1.1.0-beta4

* 修改注入方法名称为AddEntityFramework

## 1.1.0-beta3

* 增加分页相关的类
* 去除common包的依赖

## 1.1.0-beta2

* 更新因为Common包升级导致的问题

## 1.1.0-beta1

* 修改版本支持.net5、.net6、.netstandard2.1
* 更新组件包版本

## 0.0.3

* 更新分页入参

## 0.0.2

* 封装简单方法
