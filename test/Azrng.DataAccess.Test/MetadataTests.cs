using Azrng.Core.Model;
using Azrng.DataAccess.DbBridge;
using Azrng.DataAccess.Dto;

namespace Azrng.DataAccess.Test;

public class MetadataTests
{
    private const string Pg = "AZRNG_DATAACCESS_PG_CONN";
    private const string My = "AZRNG_DATAACCESS_MYSQL_CONN";
    private const string Ch = "AZRNG_DATAACCESS_CH_CONN";

    public sealed class DatabaseFactAttribute : FactAttribute
    {
        public DatabaseFactAttribute(string name)
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name)))
                Skip = $"未设置独立测试数据库连接 {name}";
        }
    }

    [Fact]
    public void ClickHouseRoutesThroughCoreTwoAndRejectsLegacyNumber()
    {
        Assert.Equal(13, (int)DatabaseType.ClickHouse);
        var config = new DataSourceConfig { Type = DatabaseType.ClickHouse, Host = "localhost", Port = 8123 };
        var bridge = DbBridgeFactory.CreateDbBridge(config);
        Assert.IsType<ClickHouseBasicDbBridge>(bridge);
        Assert.IsType<Helper.ClickHouseDbHelper>(bridge.DbHelper);
        Assert.Equal(13, (int)bridge.DatabaseType);
        Assert.IsType<ClickHouseBasicDbBridge>(DbBridgeFactory.CreateDbBridge(DatabaseType.ClickHouse, "invalid"));
        Assert.Equal(DatabaseType.Kdbndp, (DatabaseType)6);
        config.Type = DatabaseType.Kdbndp;
        Assert.Throws<ArgumentOutOfRangeException>(() => DbBridgeFactory.CreateDbBridge(config));
        Assert.Throws<ArgumentOutOfRangeException>(() => DbBridgeFactory.CreateDbBridge(config.Type, "invalid"));
    }

    [Fact]
    public void ClickHouseHonorsExplicitUserName()
    {
        var bridge = DbBridgeFactory.CreateDbBridge(new DataSourceConfig
        {
            Type = DatabaseType.ClickHouse, Host = "localhost", Port = 8123, DbName = "default", User = "metadata_reader"
        });
        var options = new ClickHouse.Client.ADO.ClickHouseConnectionStringBuilder(bridge.DbHelper.ConnectionString);
        Assert.Equal("metadata_reader", options.Username);
    }

    [Theory]
    [InlineData(DatabaseType.MySql, true)]
    [InlineData(DatabaseType.PostgresSql, true)]
    [InlineData(DatabaseType.ClickHouse, false)]
    public async Task MetadataCanBeCancelledBeforeOpening(DatabaseType type, bool relational)
    {
        var bridge = DbBridgeFactory.CreateDbBridge(type, "invalid");
        var capabilities = bridge.GetCapabilities();
        Assert.Equal(relational, capabilities.SupportsForeignKeys);
        Assert.Equal(relational, capabilities.SupportsTransactions);
        Assert.Equal(relational, capabilities.PrimaryKeyIsUnique);
        Assert.True(capabilities.SupportsCommentEditing);
        var ct = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bridge.GetColumnListAsync("s", "t", ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bridge.GetTableDdlAsync("s", "t", ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bridge.GetTableRowEstimateAsync("s", "t", ct));
    }

    [Fact]
    public async Task AllLegacyMetadataQueriesHaveCancellableOverloads()
    {
        var bridge = DbBridgeFactory.CreateDbBridge(DatabaseType.PostgresSql, "invalid");
        var api = typeof(IBasicDbBridge);
        var legacy = api.GetMethods().Where(m => m.Name.EndsWith("Async") &&
            m.GetParameters().All(p => p.ParameterType != typeof(CancellationToken))).ToList();
        Assert.Equal(22, legacy.Count);
        foreach (var method in legacy)
        {
            var parameters = method.GetParameters();
            var overload = api.GetMethod(method.Name, parameters.Select(p => p.ParameterType).Append(typeof(CancellationToken)).ToArray());
            Assert.NotNull(overload);
            Assert.Equal(method.ReturnType, overload.ReturnType);
            var args = parameters.Select(_ => (object)"test").Append(new CancellationToken(true)).ToArray();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => (Task)overload.Invoke(bridge, args)!);
        }
    }

    [Fact]
    public async Task UnsupportedProviderDoesNotInventMetadata()
    {
        var bridge = DbBridgeFactory.CreateDbBridge(DatabaseType.Sqlite, "invalid");
        Assert.Null(bridge.GetCapabilities().SupportsTransactions);
        Assert.Null(new ColumnInfoDto().IsInsertable);
        await Assert.ThrowsAsync<NotSupportedException>(() => bridge.GetTableDdlAsync("s", "t"));
        await Assert.ThrowsAsync<NotSupportedException>(() => bridge.GetTableRowEstimateAsync("s", "t"));
    }

    private sealed class SlowBridge(string connection) : PostgreBasicDbBridge(connection)
    {
        public override Dictionary<string, string> QuerySqlMap => new()
        {
            ["SchemaName"] = "select 'test' from pg_sleep(15)"
        };
    }

    [DatabaseFact(Pg)]
    public async Task CancelDuringMetadataQueryAndReuseConnectionPool()
    {
        IBasicDbBridge bridge = new SlowBridge(Environment.GetEnvironmentVariable(Pg)!);
        Assert.True(await bridge.DbHelper.ConnectionTestAsync());
        using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bridge.GetSchemaNameListAsync(source.Token));
        Assert.True(await bridge.DbHelper.ConnectionTestAsync());
    }

    [DatabaseFact(Pg)]
    public async Task PostgresCatalogResolvesPartitionsKeysViewsAndOverloads()
    {
        var bridge = DbBridgeFactory.CreateDbBridge(DatabaseType.PostgresSql, Environment.GetEnvironmentVariable(Pg)!);
        var db = bridge.DbHelper;
        var schema = "catalog_" + Guid.NewGuid().ToString("N");
        var remote = schema + "_remote";
        await db.ExecuteAsync($"CREATE SCHEMA {schema}");
        try
        {
            await db.ExecuteAsync($"""
                CREATE SCHEMA {remote};
                CREATE TABLE {remote}.parent (a int, b int, PRIMARY KEY (a,b));
                CREATE TABLE {schema}.part (id int) PARTITION BY RANGE(id);
                CREATE TABLE {schema}.child (x int, y int, price numeric(15,3), tags text[],
                    CONSTRAINT ref FOREIGN KEY(y,x) REFERENCES {remote}.parent(a,b));
                CREATE TABLE {schema}.second (x int, y int,
                    CONSTRAINT ref FOREIGN KEY(x,y) REFERENCES {remote}.parent(a,b));
                CREATE UNIQUE INDEX composite ON {schema}.child (price) INCLUDE (x);
                CREATE UNIQUE INDEX partial ON {schema}.child (x) WHERE x > 0;
                COMMENT ON TABLE {schema}.child IS '说明';
                CREATE MATERIALIZED VIEW {schema}.snap AS SELECT * FROM {schema}.child;
                CREATE VIEW {remote}.snap AS SELECT * FROM {remote}.parent;
                CREATE FUNCTION {schema}.twice(i int) RETURNS int LANGUAGE sql AS 'SELECT $1 * 2';
                CREATE FUNCTION {schema}.twice(i numeric) RETURNS numeric LANGUAGE sql AS 'SELECT $1 * 2';
                CREATE AGGREGATE {schema}.total(int) (SFUNC = int4pl, STYPE = int);
                """);

            var list = await bridge.GetTableInfoListAsync(schema);
            Assert.True(Assert.Single(list, t => t.TableName == "part").CanInsert);
            Assert.Equal("说明", Assert.Single(list, t => t.TableName == "child").TableComment);
            Assert.True(Assert.Single(await bridge.GetTableNameListAsync(), t => t.SchemaName == schema && t.TableName == "part").CanInsert);
            Assert.NotEmpty(Assert.Single(await bridge.GetSchemaListAsync(), item => item.SchemaName == schema).SchemaOwner);

            var columns = (await bridge.GetColumnListAsync(schema, "child")).ToDictionary(c => c.ColumnName);
            Assert.True(columns["price"].IsUnique);
            Assert.False(columns["x"].IsUnique);
            Assert.Equal("numeric(15,3)", columns["price"].NativeType);
            Assert.Equal("text[]", columns["tags"].NativeType);
            var keys = await bridge.GetForeignListAsync(schema);
            Assert.Equal(4, keys.Count);
            Assert.All(keys, fk => Assert.Equal(remote, fk.ForeignSchemaName));
            var child = await bridge.GetForeignListAsync(schema, "child");
            Assert.Equal(new[] { ("y", "a"), ("x", "b") }, child.Select(k => (k.ColumnName, k.ForeignColumnName)));
            var view = Assert.Single(await bridge.GetSchemaViewListAsync(schema));
            Assert.True(view.IsMaterialized);
            Assert.Contains("child", view.ViewDefinition);
            Assert.Equal(4, (await bridge.GetColumnListAsync(schema, "snap")).Count);

            var routines = await bridge.GetSchemaRoutineListAsync(schema);
            Assert.Equal(3, routines.Count);
            var defs = await bridge.GetSchemaRoutineOverloadsAsync(schema, "twice");
            Assert.Equal(2, defs.Count);
            Assert.All(defs, d => Assert.Contains("CREATE OR REPLACE FUNCTION", d.RoutineDefinition));
            Assert.Contains("AGGREGATE", (await bridge.GetSchemaRoutineAsync(schema, "total"))!.RoutineDefinition);
            Assert.Equal(3, (await bridge.GetSchemaProcListAsync(schema)).Count);
        }
        finally
        {
            await db.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
            await db.ExecuteAsync($"DROP SCHEMA IF EXISTS {remote} CASCADE");
        }
    }

    [DatabaseFact(Pg)]
    public Task PostgresCompositeKey() => VerifyCompositeKey(DatabaseType.PostgresSql, Pg, "public");

    [DatabaseFact(My)]
    public Task MySqlCompositeKey() => VerifyCompositeKey(DatabaseType.MySql, My, null);

    private static async Task VerifyCompositeKey(DatabaseType type, string key, string? schema)
    {
        var bridge = DbBridgeFactory.CreateDbBridge(type, Environment.GetEnvironmentVariable(key)!);
        var db = bridge.DbHelper;
        schema ??= await db.QueryScalarAsync<string>("SELECT DATABASE()") ?? throw new InvalidOperationException("未选中数据库");
        var table = "pk_" + Guid.NewGuid().ToString("N");
        var target = type == DatabaseType.PostgresSql ? $"public.{table}" : table;
        await db.ExecuteAsync($"CREATE TABLE {target} (id int, tenant_id int, PRIMARY KEY (tenant_id, id))");
        try
        {
            var columns = await bridge.GetColumnListAsync(schema, table);
            Assert.Equal(2, columns.Count);
            Assert.All(columns, c =>
            {
                Assert.True(c.IsPrimaryKeyUnique);
                Assert.False(c.IsUnique);
            });
            await db.ExecuteAsync($"INSERT INTO {target} VALUES (1,1),(1,2)");
            Assert.Equal(2, await db.QueryScalarAsync<int>($"SELECT COUNT(*) FROM {target}"));
            if (type == DatabaseType.PostgresSql)
            {
                Assert.Contains("PRIMARY KEY (tenant_id, id)", (await bridge.GetTableDdlAsync(schema, table))!.Sql);
                Assert.Null((await bridge.GetTableRowEstimateAsync(schema, table))!.RowCount);
                await db.ExecuteAsync($"DELETE FROM {target}");
                await db.ExecuteAsync($"ANALYZE {target}");
                Assert.Equal(0L, (await bridge.GetTableRowEstimateAsync(schema, table))!.RowCount);
            }
        }
        finally
        {
            await db.ExecuteAsync($"DROP TABLE {target}");
        }
    }

    [Theory]
    [InlineData("3000000000", 3000000000L)]
    [InlineData("-1", null)]
    [InlineData("0", 0L)]
    [InlineData("18446744073709551615", null)]
    [InlineData(null, null)]
    public async Task EstimatesNeverTruncateOrReadUserRows(string? raw, long? expected)
    {
        var helper = System.Reflection.DispatchProxy.Create<IDbHelper, CatalogResult>();
        ((CatalogResult)helper).Value = raw;
        var bridge = new EstimateBridge(helper);
        var estimate = await bridge.GetTableRowEstimateAsync("s", "t");
        Assert.NotNull(estimate);
        Assert.Equal(expected, estimate.RowCount);
    }

    private sealed class EstimateBridge(IDbHelper helper) : PostgreBasicDbBridge("invalid")
    {
        public override IDbHelper DbHelper => helper;
    }

    public class CatalogResult : System.Reflection.DispatchProxy
    {
        public string? Value { get; set; }

        protected override object Invoke(System.Reflection.MethodInfo? method, object?[]? args)
        {
            Assert.Equal(nameof(IDbHelper.QueryArrayAsync), method!.Name);
            var sql = Assert.IsType<string>(args![0]);
            Assert.Contains("pg_class", sql);
            Assert.DoesNotContain("COUNT(", sql, StringComparison.OrdinalIgnoreCase);
            return Task.FromResult(new[] { new object[] { (object?)Value ?? DBNull.Value } });
        }
    }

    [DatabaseFact(Pg)]
    public Task PostgreSqlColumns() => Verify(DatabaseType.PostgresSql, Pg, "public",
        "(id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY, v int DEFAULT 5, calc int GENERATED ALWAYS AS (v+1) STORED, seq serial, other_id int GENERATED BY DEFAULT AS IDENTITY)",
        ColumnGenerationKind.IdentityAlways, ColumnGenerationKind.Stored);

    [DatabaseFact(My)]
    public async Task MySqlColumns()
    {
        var schema = await DbBridgeFactory.CreateDbBridge(DatabaseType.MySql, Environment.GetEnvironmentVariable(My)!)
            .DbHelper.QueryScalarAsync<string>("SELECT DATABASE()");
        await Verify(DatabaseType.MySql, My, schema!,
            "(id int AUTO_INCREMENT PRIMARY KEY, v int DEFAULT 5, calc int AS (v+1) STORED, virt int AS (v*2) VIRTUAL, code varchar(12) CHARACTER SET utf8mb4 DEFAULT '示例' UNIQUE)",
            ColumnGenerationKind.AutoIncrement, ColumnGenerationKind.Stored);
    }

    [DatabaseFact(Ch)]
    public async Task ClickHouseRoutesLiveConfigToConfiguredDatabase()
    {
        var options = new ClickHouse.Client.ADO.ClickHouseConnectionStringBuilder(Environment.GetEnvironmentVariable(Ch)!);
        var config = new DataSourceConfig
        {
            Type = DatabaseType.ClickHouse, Host = options.Host, Port = options.Port, DbName = options.Database,
            User = options.Username, Password = options.Password
        };
        var bridge = DbBridgeFactory.CreateDbBridge(config);
        Assert.Equal(options.Database, await bridge.DbHelper.QueryScalarAsync<string>("SELECT currentDatabase()"));
        Assert.Equal(options.Username, await bridge.DbHelper.QueryScalarAsync<string>("SELECT currentUser()"));
    }

    [DatabaseFact(Ch)]
    public Task ClickHouseColumns() => Verify(DatabaseType.ClickHouse, Ch, "default",
        "(id UInt64, v Int32 DEFAULT 5, calc Int32 MATERIALIZED v+1, virt Int32 ALIAS v*2, tmp Int32 EPHEMERAL 0, items Array(Nullable(Int32)), tag LowCardinality(Nullable(String)), color Enum8('red'=1, 'blue'=2), amount Decimal(12,2), fixed FixedString(16), INDEX by_v v TYPE minmax GRANULARITY 1) ENGINE = MergeTree ORDER BY id",
        ColumnGenerationKind.None, ColumnGenerationKind.Materialized);

    private static async Task Verify(DatabaseType type, string key, string schema, string definition,
        ColumnGenerationKind idKind, ColumnGenerationKind computedKind)
    {
        var bridge = DbBridgeFactory.CreateDbBridge(type, Environment.GetEnvironmentVariable(key)!);
        var pg = type == DatabaseType.PostgresSql;
        var ch = type == DatabaseType.ClickHouse;
        var quote = pg ? "\"" : "`";
        var table = $"元数据 {quote}{Guid.NewGuid():N}";
        var target = quote + schema.Replace(quote, quote + quote) + quote + "." +
                     quote + table.Replace(quote, quote + quote) + quote;
        var db = bridge.DbHelper;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        Assert.Contains(schema, await bridge.GetSchemaNameListAsync(ct));
        Assert.Null(await bridge.GetTableDdlAsync(schema, table, ct));
        Assert.Null(await bridge.GetTableRowEstimateAsync(schema, table, ct));
        await db.ExecuteAsync($"CREATE TABLE {target} {definition}");
        try
        {
            var columns = await bridge.GetColumnListAsync(schema, table, ct);
            var all = await bridge.GetColumnListAsync(schema, ct);
            Assert.NotEmpty(columns);
            foreach (var col in columns)
            {
                var other = Assert.Single(all, c => c.TableName == table && c.ColumnName == col.ColumnName);
                Assert.Equal((col.GenerationKind, col.GenerationExpression, col.IsInsertable, col.IsUpdatable, col.IsPrimaryKeyUnique),
                    (other.GenerationKind, other.GenerationExpression, other.IsInsertable, other.IsUpdatable, other.IsPrimaryKeyUnique));
            }

            var byName = columns.ToDictionary(c => c.ColumnName);
            Assert.Equal(!ch, byName["id"].IsUnique);
            Assert.All(columns, col => Assert.NotEmpty(col.NativeType));
            var tableInfo = Assert.Single(await bridge.GetTableInfoListAsync(schema, ct), t => t.TableName == table);
            Assert.True(tableInfo.RowEstimate is null or >= 0);
            if (!pg)
            {
                var indexes = await bridge.GetIndexListAsync(schema, table, ct);
                if (ch)
                {
                    Assert.Contains(indexes, i => i.IndexName == "by_v" && i.Indexdef.Contains("minmax"));
                }
                else
                {
                    Assert.Contains(indexes, i => i.Indisprimary && i.IndexName == "PRIMARY");
                    Assert.True(byName["code"].IsUnique);
                    Assert.Equal("varchar(12)", byName["code"].NativeType);
                    Assert.Equal("utf8mb4", byName["code"].CharacterSetName);
                    Assert.NotEmpty(byName["code"].CollationName!);
                    Assert.Equal("示例", byName["code"].RawDefault);
                    Assert.Contains("auto_increment", byName["id"].Extra);
                    Assert.NotEmpty(byName["calc"].ComputedExpression!);
                }
            }

            var viewName = "v_" + Guid.NewGuid().ToString("N");
            var viewTarget = quote + schema.Replace(quote, quote + quote) + quote + "." + quote + viewName + quote;
            await db.ExecuteAsync($"CREATE VIEW {viewTarget} AS SELECT id FROM {target}");
            try
            {
                Assert.DoesNotContain(await bridge.GetTableInfoListAsync(schema), t => t.TableName == viewName);
                var view = await bridge.GetSchemaViewAsync(schema, viewName, ct);
                Assert.NotNull(view);
                Assert.Contains("SELECT", view.ViewDefinition, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                await db.ExecuteAsync($"DROP VIEW {viewTarget}");
            }
            Assert.Equal(idKind, byName["id"].GenerationKind);
            Assert.True(byName["id"].IsPrimaryKey);
            Assert.Equal(!ch, byName["id"].IsPrimaryKeyUnique);
            Assert.Equal(!pg, byName["id"].IsInsertable);
            Assert.Equal(!ch && !pg, byName["id"].IsUpdatable);
            Assert.Equal(ColumnGenerationKind.Default, byName["v"].GenerationKind);
            Assert.True(byName["v"].IsInsertable);
            Assert.Null(byName["v"].IsPrimaryKeyUnique);
            Assert.Equal(computedKind, byName["calc"].GenerationKind);
            Assert.False(byName["calc"].IsInsertable);
            Assert.False(byName["calc"].IsUpdatable);
            Assert.NotEmpty(byName["calc"].GenerationExpression!);
            if (pg)
            {
                Assert.Equal(ColumnGenerationKind.Sequence, byName["seq"].GenerationKind);
                Assert.Equal(ColumnGenerationKind.IdentityByDefault, byName["other_id"].GenerationKind);
                Assert.True(byName["other_id"].IsInsertable);
            }
            else
            {
                Assert.Equal(ch ? ColumnGenerationKind.Alias : ColumnGenerationKind.Virtual, byName["virt"].GenerationKind);
                Assert.False(byName["virt"].IsInsertable);
                if (ch)
                {
                    Assert.True(byName["tmp"].IsInsertable);
                    Assert.False(byName["items"].IsNull);
                    Assert.True(byName["tag"].IsNull);
                    Assert.StartsWith("Enum8", byName["color"].ColumnType);
                    Assert.False(byName["color"].IsNull);
                    Assert.Equal("12", byName["amount"].ColumnLength);
                    Assert.Equal("16", byName["fixed"].ColumnLength);
                    Assert.Equal("12", all.Single(c => c.TableName == table && c.ColumnName == "amount").ColumnLength);
                }
            }

            await db.ExecuteAsync(ch ? $"INSERT INTO {target} (id, v) VALUES (1,7),(1,8)" :
                pg ? $"INSERT INTO {target} (v) VALUES (7),(8)" : $"INSERT INTO {target} (v,code) VALUES (7,DEFAULT),(8,'另一个')");
            Assert.Equal(17, await db.QueryScalarAsync<long>($"SELECT SUM(calc) FROM {target}"));
            var ddl = await bridge.GetTableDdlAsync(schema, table, ct);
            Assert.NotNull(ddl);
            Assert.Equal(!pg, ddl.IsNative);
            Assert.Contains("CREATE TABLE", ddl.Sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("calc", ddl.Sql);
            if (pg)
            {
                Assert.NotEmpty(ddl.Limitations!);
                Assert.Contains("PRIMARY KEY", ddl.Sql);
                Assert.Contains("IDENTITY", ddl.Sql);
                await db.ExecuteAsync($"ANALYZE {target}");
            }

            var estimate = await bridge.GetTableRowEstimateAsync(schema, table, ct);
            Assert.NotNull(estimate);
            Assert.NotEmpty(estimate.Source);
            Assert.False(estimate.IsExact);
            Assert.True(estimate.RowCount is null or >= 0);
            if (pg)
            {
                Assert.Equal(2, estimate.RowCount);
                Assert.Equal(2L, Assert.Single(await bridge.GetTableInfoListAsync(schema), t => t.TableName == table).RowEstimate);
            }
            Assert.NotEmpty(await bridge.GetColumnListAsync(schema, table));
        }
        finally
        {
            await db.ExecuteAsync($"DROP TABLE {target}");
        }
    }
}
