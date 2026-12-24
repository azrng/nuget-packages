# Azrng.DataAccess 变更记录

### 1.1.0-beta2

- 对齐 Azrng.Core 2.1.0，旧版数字枚举需要按来源迁移并重编译消费端，详见 README。
- 表清单补充估算，列补充原生类型与单列唯一性。完善三库视图、索引和 MySQL 列定义，支持 PostgreSQL 架构所有者、表权限、跨架构复合外键及例程重载。

### 1.1.0-beta1

- 为原有 22 个元数据查询增加可取消重载，保留旧签名。
- MySQL、PostgreSQL、ClickHouse 补充列生成方式、表达式、可写性和主键整体唯一性，提供表定义、行数估算和方言能力。
- 修复 ClickHouse 配置中的非默认用户名、枚举列长度解析和嵌套可空性判断，补充库列表查询。

### 1.0.0-beta7

- `ExecuteAsync` 和 `QueryArrayAsync` 新增命令超时重载。
- 上述两个方法及 `QueryAsync<T>`、`GetSplitPageDataAsync<T>` 支持取消令牌，保留原有签名。
- 新增 `OpenSessionAsync`，可在同一连接上执行多条命令并管理事务。
- 新增 `QueryArrayLimitedAsync`，按数据行数限制结果并返回 `WasTruncated`。
- 连接测试支持取消，数据源配置新增 `ConnectTimeout`。
- `QueryScalarAsync<T>`、`QueryFirstAsync<T>`、`QueryFirstOrDefaultAsync<T>` 和 `GetDataCountAsync` 新增命令超时与取消重载。

### 1.0.0-beta6

- 修复动态 SQL 嵌套条件、首项 `OR` 和带表名前缀或引号的字段参数绑定问题。
- 修复大页码分页溢出，减少查询结果的重复复制。
- 连接串解析失败且无法确定带引号的凭据边界时，整体脱敏。
- 动态分页的页码和每页条数必须为正数。标量比较只接受一个有效值，多值匹配请使用 `In` 或 `NotIn`。

### 1.0.0-beta5

- 合并 `Azrng.Database.DynamicSqlBuilder` 为 `Azrng.DataAccess` 内置动态 SQL 构建模块
- 保留 `Azrng.Database.DynamicSqlBuilder` 命名空间和 `DynamicSqlBuilderHelper` 等核心 API，降低迁移成本
- 补充动态 SQL 构建模块的 README 使用示例、迁移说明和方言支持边界
- 当前动态 SQL 构建模块仅声明支持并验证 PostgreSQL 方言，其他数据库方言保留扩展点但暂未承诺可用

### 1.0.0-beta4

- 新增 `DataSourceConnectionStringBuilder`，统一 6 种数据库的连接字符串构建逻辑
- 新增 `MaskConnectionString` 脱敏方法，支持日志安全输出
- 新增 `GetMaskedConnectionString()` 扩展方法与 `DbHelperBase.MaskedConnectionString` 属性
- 修正 `PostgresSql` 构建器 `PersistSecurityInfo` 为 `false`（增强安全性）

### 1.0.0-beta3

- 新增数据库名列表查询接口 `GetDatabaseNameListAsync`
- 新增表时间戳查询接口 `GetTableTimestampAsync`
- 补充 MySQL、SQL Server、PostgreSQL、Oracle 的数据库列表元数据查询支持
- 补充 MySQL、SQL Server 的表创建时间和修改时间查询支持

### 1.0.0-beta2

- 添加MySQL视图和函数操作

### 1.0.0-beta1

-  支持 6 种主流数据库（MySQL、SQL Server、PostgreSQL、SQLite、ClickHouse、Oracle）
-  工厂模式创建数据库桥接
-  分页查询功能
-  参数化查询（防 SQL 注入）
-  异步操作
-  事务支持
-  连接池管理（MySQL/PostgreSQL）
-  基于 Dapper ORM
-  支持 .NET 8.0/9.0/10.0
