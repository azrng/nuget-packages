# Azrng.DataAccess

基于 Dapper 的数据访问库，提供异步查询、分页和数据库元数据读取，支持 .NET 8、9、10。内置的动态 SQL 构建模块目前只支持 PostgreSQL。

## 安装

```bash
# Package Manager
Install-Package Azrng.DataAccess -Version 1.0.0-beta5

# .NET CLI
dotnet add package Azrng.DataAccess --version 1.0.0-beta5
```

## 快速开始

### 通过工厂创建

```csharp
using Azrng.Core.Model;
using Azrng.DataAccess;

// connectionString 由宿主从配置中读取。
var bridge = DbBridgeFactory.CreateDbBridge(DatabaseType.MySql, connectionString);
IDbHelper dbHelper = bridge.DbHelper;
var user = await dbHelper.QueryFirstOrDefaultAsync<User>(
    "SELECT * FROM Users WHERE UserId = @UserId",
    new { UserId = 1 });
```

### 在宿主中注册依赖注入

使用 Microsoft.Extensions.DependencyInjection 的宿主可以自行注册 `IDbHelper`。下面的示例使用 ASP.NET Core 的 `builder`。

```csharp
using Azrng.Core.Model;
using Azrng.DataAccess;

var connectionString = builder.Configuration.GetConnectionString("Main")
    ?? throw new InvalidOperationException("请配置 ConnectionStrings:Main");

builder.Services.AddScoped<IDbHelper>(_ =>
    DbBridgeFactory.CreateDbBridge(DatabaseType.MySql, connectionString).DbHelper);
```

## 支持的数据库

| 数据库 | DatabaseType | 说明 |
|--------|--------------|------|
| MySQL | `DatabaseType.MySql` | 最流行的开源数据库 |
| SQL Server | `DatabaseType.SqlServer` | 微软官方数据库 |
| PostgreSQL | `DatabaseType.PostgresSql` | 功能强大的开源数据库 |
| SQLite | `DatabaseType.Sqlite` | 轻量级嵌入式数据库 |
| ClickHouse | `DatabaseType.ClickHouse` | 大数据分析列式数据库 |
| Oracle | `DatabaseType.Oracle` | 企业级数据库 |

## 常用 API

```csharp
var rows = await dbHelper.QueryAsync<User>("SELECT * FROM Users");
var total = await dbHelper.GetDataCountAsync("SELECT * FROM Users");
var page = await dbHelper.GetSplitPageDataAsync<User>(
    "SELECT * FROM Users", pageIndex: 1, pageSize: 20,
    orderColumn: "UserId", orderDirection: "DESC");
```

分页从第 1 页开始，页码和每页条数都必须为正数。需要稳定的分页结果时，请同时指定排序列和方向，并确保排序键唯一。

每次调用 `IDbHelper` 的查询或执行方法都会单独获取连接。需要跨语句事务时，请由调用方管理同一条数据库连接和事务。

## 高级用法

### 动态 SQL 构建模块

`Azrng.DataAccess` 内置 `Azrng.Database.DynamicSqlBuilder` 模块，用于根据查询条件生成参数化 SQL 和 `Dapper.DynamicParameters`。该模块已并入 `Azrng.DataAccess` 包，不再作为独立包发布。

从 `Azrng.Database.DynamicSqlBuilder` 迁移时，只需要安装或引用 `Azrng.DataAccess`，原有命名空间和核心 API 保持不变：

> 方言支持：当前仅 PostgreSQL 方言经过支持与验证。`SqlBuilderOptions.Dialect` 和 `SqlDialectService` 已作为后续扩展点保留，但 MySQL、SQL Server、SQLite、ClickHouse、Oracle 等方言暂未承诺可用。

```csharp
using Azrng.Core.Model;
using Azrng.DataAccess;
using Azrng.Database.DynamicSqlBuilder;
using Azrng.Database.DynamicSqlBuilder.Model;

var postgres = DbBridgeFactory.CreateDbBridge(DatabaseType.PostgresSql, postgresConnectionString).DbHelper;
var whereClauses = new List<SqlWhereClauseInfoDto>
{
    new("status", new List<FieldValueInfoDto> { new(1) }, MatchOperator.Equal, valueType: typeof(int)),
    new("creator", new List<FieldValueInfoDto> { new("admin") }, MatchOperator.Like)
};

var sortFields = new List<SortFieldDto>
{
    new("create_time", asc: false)
};

var (sql, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
    tableName: "public.inventory_details",
    necessaryCondition: string.Empty,
    queryResultFields: new List<string> { "product_id", "creator", "create_time" },
    sqlWhereClauses: whereClauses,
    pageIndex: 1,
    pageSize: 20,
    sortFields: sortFields);

var rows = await postgres.QueryAsync<InventoryDetail>(sql, parameters);
```

当前 PostgreSQL 方言行为：

- `IN` 使用 `field = ANY(@parameter)`。
- `NOT IN` 使用 `field != ALL(@parameter)`。
- 分页使用 `LIMIT ... OFFSET ...`。
- 标量比较只接受一个有效值，多值匹配请使用 `In` 或 `NotIn`。嵌套条件按括号分组，逻辑运算符只连接有效条件。
- 字段值通过 `DynamicParameters` 传递，表名、字段名和排序字段默认启用格式校验。`necessaryCondition` 是宿主提供的 SQL 片段，只传入可信的固定条件，用户输入应通过 `sqlWhereClauses` 绑定。
- 测试工程从环境变量 `AZRNG_DATAACCESS_PG_CONN` 读取 PostgreSQL 测试库连接串，只读查询系统目录验证分组、分页和计数。未设置时跳过该集成测试。

后续扩展其他数据库方言时，应在 `SqlDialectService` 中补齐并验证以下差异：

- `IN/NOT IN` 集合参数展开或数组参数策略。
- 分页语法与排序要求。
- 参数名前缀及 Dapper Provider 兼容性。
- `LIKE` 转义字符和转义子句。

### 连接池配置（MySQL/PostgreSQL）

```csharp
var config = new DataSourceConfig
{
    Type = DatabaseType.MySql,
    Host = "localhost",
    Port = 3306,
    DbName = "mydb",
    User = userName,
    Password = password,
    Pooling = true,
    MinPoolSize = 5,
    MaxPoolSize = 100
};

var dbHelper = DbBridgeFactory.CreateDbBridge(config).DbHelper;
```

### 连接字符串安全

`DataSourceConnectionStringBuilder` 统一负责连接字符串的构建与脱敏，避免各 DbHelper 分散拼接带来的安全隐患。

```csharp
// 使用 DataSourceConfig 构建连接字符串（推荐）
var connectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.MySql, config);

// 脱敏连接字符串（用于日志输出等场景）
var masked = DataSourceConnectionStringBuilder.MaskConnectionString(connectionString);
// 输出示例: "Server=localhost;Database=mydb;User Id=***;Password=***;..."

// 通过 IDbHelper 扩展方法获取脱敏连接字符串
var maskedFromHelper = dbHelper.GetMaskedConnectionString();

// DbHelperBase 派生类也暴露了 MaskedConnectionString 属性
if (dbHelper is Azrng.DataAccess.Helper.DbHelperBase helper)
{
    var maskedProperty = helper.MaskedConnectionString;
}
```

**支持脱敏的字段**：`Password`、`Pwd`、`User Id`、`UserID`、`Username`、`User`、`UID`。解析失败且带引号的凭据边界不明确时，整个结果返回 `***`。

> 注意：直接传入明文连接字符串的构造方式（`new MySqlDbHelper(connectionString)`）仍然保留用于兼容，但运行时会持有完整连接字符串。推荐使用 `DataSourceConfig` 构造方式。

## 版本历史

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

## License

MIT License
