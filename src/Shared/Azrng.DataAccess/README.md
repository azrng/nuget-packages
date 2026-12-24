# Azrng.DataAccess

基于 Dapper 的数据访问库，提供异步查询、分页和数据库元数据读取，支持 .NET 8、9、10。内置的动态 SQL 构建模块目前只支持 PostgreSQL。

## 安装

```bash
# Package Manager
Install-Package Azrng.DataAccess -Version 1.1.0-beta1

# .NET CLI
dotnet add package Azrng.DataAccess --version 1.1.0-beta1
```

**升级提示**　1.1.0-beta1 仍在本地联调。依赖版本已统一到 Azrng.Core 2.1.0，请将消费端及所有引用 DatabaseType 的程序集一起重新编译。1.15.8 的 ClickHouse 枚举值为 6，2.1.0 中 6 表示 Kdbndp，ClickHouse 为 13。旧程序可能内嵌旧数值。仅替换 DLL 会导致工厂无法识别。已有数字配置请按来源版本和数据库类型确认后迁移，不能无条件将所有 6 替换成 13。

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

### 命令超时与取消

`commandTimeout` 的单位是秒，传 `null` 沿用默认设置。调用方可将面板的停止按钮绑定到 `source.Cancel()`，或直接传入请求的取消令牌。超时和取消的实际响应时间取决于数据库驱动。

```csharp
using var source = new CancellationTokenSource();
var token = source.Token;
var argsForQuery = new { Id = 1 };
var rows = await dbHelper.QueryArrayAsync("SELECT * FROM Users WHERE UserId = @Id",
    argsForQuery, header: true, commandTimeout: 15, cancellationToken: token);
var count = await dbHelper.ExecuteAsync("UPDATE Users SET Active = @Active WHERE UserId = @Id",
    new { Id = 1, Active = true }, commandTimeout: 15, cancellationToken: token);
```

使用新重载时须显式传入前面的参数，无 SQL 参数时传 `null`。直接实现 `IDbHelper` 的第三方类需要实现新重载，否则调用新重载会抛出 `NotSupportedException`。

### 读取元数据

下例沿用前文创建的桥接和取消令牌。MySQL、ClickHouse 的 `schemaName` 传库名，PostgreSQL 传当前库中的架构名。

```csharp
var capabilities = bridge.GetCapabilities();
var columns = await bridge.GetColumnListAsync(schemaName, tableName, token);
var writable = columns.Where(c => c.IsInsertable == true).ToArray();
var ddl = await bridge.GetTableDdlAsync(schemaName, tableName, token);
var estimate = await bridge.GetTableRowEstimateAsync(schemaName, tableName, token);
```

| 字段 | 使用规则 |
|---|---|
| NativeType、IsUnique | 原生类型与单列唯一性。PostgreSQL 排除部分索引，INCLUDE 字段不计入键宽。MySQL 按单列主键或唯一索引判断。ClickHouse 返回 false。 |
| GenerationKind、GenerationExpression | 生成方式和数据库返回的表达式或默认值。无需构造的表达式可为空，内容仅用于展示。 |
| IsInsertable、IsUpdatable | 普通命令可否显式赋值，未知为 null。还需确认引擎、表类型、权限和设置。允许赋值的自增、序列、BY DEFAULT 标识列一般仍建议省略。 |
| IsPrimaryKeyUnique | 仅针对主键整体，复合主键成员不能单独推导唯一性。非主键或未知时为空。 |
| GetCapabilities() | 返回方言的外键、注释修改、多语句事务和主键唯一性能力。未知为 null。MySQL 以 InnoDB 为前提，DDL 可能隐式提交。ClickHouse 不提供常规外键、多表批次回滚和主键唯一保证。 |

MySQL 虚拟和存储生成列、PostgreSQL 计算列及 ALWAYS 标识列、ClickHouse 的 ALIAS 与 MATERIALIZED 列不允许普通显式赋值。ClickHouse EPHEMERAL 可作为输入，不作为普通持久列读取。遇到 `Unknown` 时先核对元数据。

表不存在或目录不可见时，表定义与行数估算返回 null。其他数据库未支持这两项查询时抛出 `NotSupportedException`。MySQL、ClickHouse 返回原生定义。PostgreSQL 返回重建的列和主键，`IsNative` 为 false，缺失项见 `Limitations`。表定义和表达式可能包含敏感信息，请勿记录到日志，也不可直接当作备份。估算只读系统目录，`RowCount` 为非负 64 位整数，未知或超限为空，`Source` 表示来源，`IsExact` 为 false，不保证反映最新写入。

旧元数据方法仍可调用。内置桥接支持执行前和执行中取消。第三方直接实现 `IBasicDbBridge` 且未实现新重载时，新查询会抛出 `NotSupportedException`。使用 `GetColumnListAsync(schemaName, cancellationToken: token)` 等明确参数，避免 `default` 字面量与表名重载产生歧义。

### 批量查询与详情

```csharp
var tables = await bridge.GetTableInfoListAsync(schemaName, token);
var views = await bridge.GetSchemaViewListAsync(schemaName, token);
var keys = await bridge.GetForeignListAsync(schemaName, token);
if (bridge.DatabaseType == DatabaseType.PostgresSql)
{
    var insertTargets = tables.Where(t => t.CanInsert == true);
    var routines = await bridge.GetSchemaRoutineListAsync(schemaName, token);
    var overloads = await bridge.GetSchemaRoutineOverloadsAsync(schemaName, routineName, token);
}
```

- 三库表列表带 `RowEstimate`，目录统计不可用时为空。PostgreSQL 普通表和分区表都参与查询，`CanInsert` 按架构 USAGE 和表 INSERT 权限计算，不能代替最终写入授权检查。表名列表保留只读表。其他提供程序未声明时该标记为空。
- PostgreSQL 的 `SchemaOwner` 返回架构所有者。外键以架构、子表、约束名分组，结果按外键位置配对，父表可在其他架构。例程清单只返回签名和注释，按名称再取所有重载。聚合只返回签名，不生成可执行定义。列生成和例程查询面向支持计算列和 prokind 的 PostgreSQL 版本。
- MySQL 的列元数据保留 `RawDefault`、`ComputedExpression`、`Extra`、`CharacterSetName`、`CollationName`，分别对应原始默认值、计算表达式、附加属性、字符集和排序规则。修改注释前还需核对原生类型、可空性与其他约束。索引列表包含主键索引。
- 视图通过 `GetSchemaViewAsync` 获取详情。PostgreSQL 和 ClickHouse 用 `IsMaterialized` 标识物化视图。ClickHouse 的索引查询返回跳数索引，Decimal 和 FixedString 的列长度取第一个数字参数。

**集成测试**　从进程环境变量 `AZRNG_DATAACCESS_PG_CONN`、`AZRNG_DATAACCESS_MYSQL_CONN`、`AZRNG_DATAACCESS_CH_CONN` 读取专用测试库连接串，缺少配置时跳过对应测试。使用可建删临时测试表的独立实例，PostgreSQL 使用 public，并需允许创建独立测试架构、例程和物化视图，MySQL 需指定库，ClickHouse 使用 default 和 HTTP 端口，用户名键为 Username。设置后在仓库根目录运行 `dotnet test test/Azrng.DataAccess.Test`。

### 连接、会话和结果行数

`DataSourceConfig.ConnectTimeout` 设置建连超时秒数，须大于零，默认沿用驱动设置。支持 PostgreSQL、MySQL、SQL Server 和 Oracle。SQLite、ClickHouse 显式设置时会抛出 `NotSupportedException`。直接传连接串时请使用驱动对应的配置。连接测试失败或超时返回 `false`，调用方取消时抛出 `OperationCanceledException`。如果驱动未及时响应取消，调用方先结束等待，库在建连操作结束后释放连接。

```csharp
var connected = await dbHelper.ConnectionTestAsync(token);
var result = await dbHelper.QueryArrayLimitedAsync(
    "SELECT * FROM Users", maxFetchRows: 500, commandTimeout: 15, cancellationToken: token);
var rowsToDisplay = result.Rows;
var showLimitNotice = result.WasTruncated;
```

表头不计入上限。读到第 501 条数据才会标记截断。该方法限制客户端保留的数据行数，驱动释放读取器时仍可能读取剩余数据。大查询建议同时使用数据库分页和命令超时。原 `QueryArrayAsync` 仍返回全部行。

每次单独调用 `dbHelper` 查询或执行都会获取独立连接。需要跨命令保留事务时，使用 `OpenSessionAsync` 获取连接，并让所有命令显式使用同一个事务。下面的示例适用于支持事务的数据库。

```csharp
await using var session = await dbHelper.OpenSessionAsync(token);
await using var transaction = await session.BeginTransactionAsync(token);
await using var command = session.CreateCommand();
command.Transaction = transaction;
command.CommandTimeout = 15;
command.CommandText = "SELECT COUNT(*) FROM Users";
var total = await command.ExecuteScalarAsync(token);
command.CommandText = "SELECT COUNT(*) FROM Orders";
var orderTotal = await command.ExecuteScalarAsync(token);
await transaction.CommitAsync(token);
```

面板跨次执行时由调用方持有连接和事务，依次执行命令，在提交、回滚或关闭面板时释放资源。不要把会话中的 SQL 交给独立的 `dbHelper.ExecuteAsync` 执行。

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

## 当前版本

### 1.1.0-beta1

- 对齐 Azrng.Core 2.1.0，旧版数字枚举需要按来源迁移并重编译消费端，详见 README。
- 表清单补充估算，列补充原生类型与单列唯一性。完善三库视图、索引和 MySQL 列定义，支持 PostgreSQL 架构所有者、表权限、跨架构复合外键及例程重载。

- 为原有 22 个元数据查询增加可取消重载，保留旧签名。
- MySQL、PostgreSQL、ClickHouse 补充列生成方式、表达式、可写性和主键整体唯一性，提供表定义、行数估算和方言能力。
- 修复 ClickHouse 配置中的非默认用户名、枚举列长度解析和嵌套可空性判断，补充库列表查询。

[完整变更记录](https://github.com/azrng/nuget-packages/blob/master/src/Shared/Azrng.DataAccess/CHANGELOG.md)

## License

MIT License
