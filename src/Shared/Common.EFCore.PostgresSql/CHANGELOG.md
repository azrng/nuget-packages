# Common.EFCore.PostgresSql 变更记录

## 1.9.0

- 支持服务端 Blazor 工作单元工厂。隔离不同上下文的 Schema 与审计字段，修复 .NET 6 批处理及工作单元条件删除误提交。

## 1.8.0

* 修复 `DeleteAsync(expression)` 返回值：`ExecuteDeleteAsync`/`DeleteRangeAsync` 直接返回删除行数，不再追加 `SaveChangesAsync`（原返回值被替换为其他挂起更改数，且会误提交无关修改）（行为变更）
* 实体程序集扫描对 `ReflectionTypeLoadException` 兜底，依赖缺失的程序集取可加载类型继续，不再导致启动失败
* 升级 Common.EFCore 1.8.0：修复仓储缓存跨 Scope 泄漏、原生 SQL 命令/连接泄漏与事务内调用失败

## 1.7.2

* 使用 `Azrng.Core.Helpers.Snowflake` 配置 WorkerId 并生成实体 ID

## 1.7.1

* 修复 DbContextOptions 创建时重复创建 ConsoleLoggerProvider 的资源泄漏风险，SQL 日志输出改由宿主应用 Logging 配置控制

## 1.6.0

* 适配Common.EFCore修改

## 1.5.0

* 支持.Net10

## 1.4.3

* 支持老的creater、modifyer、modify_time

## 1.4.2

* 更新注入问题，释放IServiceProvider

## 1.4.1

* 修复目录引用问题

## 1.4.0

* 调整目录

## 1.4.0-beta5

* IBaseRepository支持指定DbContext

## 1.4.0-beta4

* 支持AddDbContextFactory

## 1.4.0-beta3

* 移除针对netstandard2.1版本的支持

## 1.4.0-beta2

* 修复包引用问题

## 1.4.0-beta1

* 支持.Net9

## 1.3.0

* 更新EFCore.NamingConventions包版本
* 增加默认注入IUnitOfWork

## 1.3.0-beta2

* 升级支持.Net8

## 1.3.0-beta1

* 增加PostgreRepository继承自BaseRepository和IBaseRepository

## 1.2.0

* 移除工作单元注入

## 1.2.0-beta2

* 新增设置时区的扩展方法
* 同步支持Common.EFCore设置时间方案

## 1.2.0-beta1

* 升级支持.net7

## 1.1.0-beta4

* 增加非追踪

## 1.1.0-beta3

* 修改注入方法名称为AddEntityFramework

## 1.0.0-beta2

* 解决不显示主键类型

## 1.0.0-beta1

* 修改版本支持.net5、.net6、.netstandard2.1

## 0.0.3

* 更新分页入参

## 0.0.2

* 封装简单方法
