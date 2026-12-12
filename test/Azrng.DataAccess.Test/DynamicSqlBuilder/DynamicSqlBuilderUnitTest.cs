using Azrng.Core.Model;
using Azrng.DataAccess.Helper;
using Azrng.Database.DynamicSqlBuilder;
using Azrng.Database.DynamicSqlBuilder.Model;
using Azrng.Database.DynamicSqlBuilder.Validation;

namespace Azrng.DataAccess.Test.DynamicSqlBuilder;

public class DynamicSqlBuilderUnitTest : IDisposable
{
    public DynamicSqlBuilderUnitTest()
    {
        SqlBuilderConfigurer.ResetToDefault();
    }

    public void Dispose()
    {
        SqlBuilderConfigurer.ResetToDefault();
    }

    [Fact]
    public void BuilderSqlQueryStatementGeneric_ShouldParameterizeComparisonOperators()
    {
        var queryFields = new List<string> { "age" };
        var whereClauses = new List<SqlWhereClauseInfoDto>
        {
            new("age", new List<FieldValueInfoDto> { new(18) }, MatchOperator.GreaterThan, valueType: typeof(int)),
            new("age", new List<FieldValueInfoDto> { new(30) }, MatchOperator.LessThanEqual, valueType: typeof(int))
        };

        var (sql, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            string.Empty,
            queryFields,
            whereClauses);

        Assert.Contains("age >", sql);
        Assert.Contains("age <=", sql);
        Assert.DoesNotContain(" > 18", sql);
        Assert.DoesNotContain(" <= 30", sql);
        Assert.Equal(2, parameters.ParameterNames.Count());
    }

    [Fact]
    public void BuilderSqlQueryStatementGeneric_ShouldParameterizeNotEqualObjectValues()
    {
        var whereClauses = new List<SqlWhereClauseInfoDto>
        {
            new("status", new List<FieldValueInfoDto> { new(5) }, MatchOperator.NotEqual, valueType: typeof(int))
        };

        var (sql, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "status" },
            whereClauses);

        Assert.Contains("status <>", sql);
        Assert.Contains("status is null", sql);
        Assert.DoesNotContain("status <> 5", sql);
        Assert.Single(parameters.ParameterNames);
    }

    [Fact]
    public void BuilderSqlQueryStatementGeneric_ShouldRejectInvalidLogicalOperator()
    {
        var whereClauses = new List<SqlWhereClauseInfoDto>
        {
            new("status", new List<FieldValueInfoDto> { new(1) }, MatchOperator.Equal, logicalOperator: "OR 1=1")
        };

        Assert.Throws<ArgumentException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "status" },
            whereClauses));
    }

    [Fact]
    public void BuilderSqlQueryStatementGeneric_ShouldSupportNestedGroupsWithoutFieldName()
    {
        var whereClauses = new List<SqlWhereClauseInfoDto>
        {
            new("status", new List<FieldValueInfoDto> { new(1) }, MatchOperator.Equal, logicalOperator: "AND", valueType: typeof(int)),
            new SqlWhereClauseInfoDto
            {
                LogicalOperator = "OR",
                NestedChildrens = new[]
                {
                    new SqlWhereClauseInfoDto("name", new List<FieldValueInfoDto> { new("alice") }, MatchOperator.Equal, logicalOperator: "AND"),
                    new SqlWhereClauseInfoDto("age", new List<FieldValueInfoDto> { new(20) }, MatchOperator.GreaterThan, logicalOperator: "OR", valueType: typeof(int))
                }
            }
        };

        var (sql, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "id", "name" },
            whereClauses);

        Assert.Contains("OR (", sql);
        Assert.Matches(@"OR\s*\(\s*name\s*=\s*@\w+\s+OR\s+age\s*>\s*@\w+\s*\)", sql);
        Assert.Equal(3, parameters.ParameterNames.Count());
    }

    [Fact]
    public void QueryAndCount_ShouldSkipEmptyGroupsAndStartWithFirstEffectivePredicate()
    {
        var empty = new SqlWhereClauseInfoDto("name", [], MatchOperator.Like);
        var clauses = new List<SqlWhereClauseInfoDto>
        {
            new() { NestedChildrens = [empty] },
            new()
            {
                LogicalOperator = "OR",
                NestedChildrens = [empty, new("users.id", [new("7", " ")], logicalOperator: "OR", valueType: typeof(int))]
            }
        };

        var (query, count, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryCountStatementGeneric(
            "users", "", ["id"], clauses);

        var name = Assert.Single(parameters.ParameterNames);
        Assert.Matches(@"^\w+$", name);
        Assert.Equal(7, parameters.Get<int>(name));
        foreach (var sql in new[] { query, count })
        {
            Assert.Matches($@"(?i)where\s+\(\s*users\.id\s*=\s*@{name}\s*\)\s*$", sql);
        }
    }

    [Theory]
    [InlineData("AND active")]
    [InlineData("or active")]
    [InlineData("WHERE active")]
    public void NecessaryCondition_ShouldBeginWithWhere(string condition)
    {
        var (sql, _) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", condition, ["id"], null);
        Assert.Matches(@"(?i)FROM users\s+WHERE\s+active\s*$", sql);
    }

    [Fact]
    public void NecessaryCondition_ShouldRejectMissingExpression()
    {
        Assert.Throws<ArgumentException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", "WHERE ", ["id"], null));
    }

    [Fact]
    public void QualifiedAndQuotedFields_ShouldUseDistinctBindableParameters()
    {
        var (sql, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", "", ["id"],
            [new("users.\"Display Name\"", [new("alice")]), new("users.\"Display Name\"", [new("bob")], logicalOperator: "OR")]);

        Assert.Equal(2, parameters.ParameterNames.Count());
        foreach (var name in parameters.ParameterNames)
        {
            Assert.Matches(@"^\w+$", name);
            Assert.Contains($"users.\"Display Name\" = @{name}", sql);
        }
    }

    [Fact]
    public void Query_ShouldAvoidOverflowOnLargePages()
    {
        var (sql, _) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", "", ["id"], null, pageIndex: 50001, pageSize: 50000);
        Assert.Contains("LIMIT 50000 OFFSET 2500000000", sql);
    }

    [Fact]
    public void InvalidNestedField_ShouldStillBeRejected()
    {
        var group = new SqlWhereClauseInfoDto
        {
            NestedChildrens = [new("bad field", [new(1)])]
        };
        Assert.Throws<ArgumentException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", "", ["id"], [group]));
    }

    [Fact]
    public void ScalarComparison_ShouldRejectMultipleValuesInsteadOfLeavingDanglingOperator()
    {
        Assert.Throws<ArgumentException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", "", ["id"], [new("id", [new(1), new(2)])]));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, -1)]
    public void Query_ShouldRejectNonPositivePagination(int pageIndex, int pageSize)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users", "", ["id"], null, pageIndex: pageIndex, pageSize: pageSize));
    }

    [PostgresFact]
    public async Task Query_ShouldBindInAndNotInWithAnExistingCondition()
    {
        var db = CreatePostgresHelper();
        var (query, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "pg_catalog.pg_namespace", "AND oid > 0", ["nspname"],
            [new("nspname", [new("pg_catalog"), new("information_schema")], MatchOperator.In),
             new("nspname", [new("information_schema")], MatchOperator.NotIn)]);

        Assert.Equal("pg_catalog", Assert.Single(await db.QueryAsync<string>(query, parameters)));
    }

    [PostgresFact]
    public async Task QueryAndCount_ShouldFilterAndPagePostgresSchemas()
    {
        var db = CreatePostgresHelper();
        const string field = "pg_namespace.\"nspname\"";
        var group = new SqlWhereClauseInfoDto
        {
            LogicalOperator = "OR",
            NestedChildrens =
            [
                new(field, [new("pg_catalog")]),
                new(field, [new("information_schema")], logicalOperator: "OR")
            ]
        };
        var (query, count, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryCountStatementGeneric(
            "pg_catalog.pg_namespace", "", [field], [group], pageIndex: 2, pageSize: 1,
            sortFields: [new("nspname", true)]);

        Assert.Equal("pg_catalog", Assert.Single(await db.QueryAsync<string>(query, parameters)));
        Assert.Equal(2, await db.QueryScalarAsync<int>(count, parameters));
    }

    private static PostgresSqlDbHelper CreatePostgresHelper() =>
        new(Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable)
            ?? throw new InvalidOperationException("未设置 PostgreSQL 测试连接串"));

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public const string Variable = "AZRNG_DATAACCESS_PG_CONN";

        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            {
                Skip = $"未设置 {Variable}，跳过 PostgreSQL 只读集成测试";
            }
        }
    }

    [Fact]
    public void BuilderSqlQueryStatementGeneric_ShouldRejectDangerousNecessaryCondition()
    {
        Assert.Throws<ArgumentException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            "where 1=1; drop table users",
            new List<string> { "id" },
            new List<SqlWhereClauseInfoDto>()));
    }

    [Fact]
    public void BuilderSqlQueryCountStatementGeneric_ShouldUsePostgresPagingSyntaxByDefault()
    {
        var (querySql, countSql, _) = DynamicSqlBuilderHelper.BuilderSqlQueryCountStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "id", "created_at" },
            Array.Empty<SqlWhereClauseInfoDto>(),
            pageIndex: 3,
            pageSize: 10,
            sortFields: new[] { new SortFieldDto("created_at", false) });

        Assert.Contains("ORDER BY created_at DESC", querySql);
        Assert.Contains("LIMIT 10 OFFSET 20", querySql);
        Assert.DoesNotContain("ORDER BY", countSql);
    }

    [Fact]
    public void BuilderSqlQueryStatementGeneric_ShouldUsePostgresAnyForInOperatorByDefault()
    {
        var inFields = new List<InOperatorFieldDto>
        {
            new("status", new object[] { 1, 2 }, typeof(int))
        };

        var (sql, parameters) = DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "id" },
            new List<SqlWhereClauseInfoDto>(),
            inOperatorFields: inFields);

        Assert.Contains("status = ANY(", sql);
        Assert.Single(parameters.ParameterNames);
    }

    [Fact]
    public void BuilderSqlQueryCountStatementGeneric_ShouldRejectUnsupportedDialect()
    {
        SqlBuilderConfigurer.Configure(options => options.Dialect = DatabaseType.SqlServer);

        var exception = Assert.Throws<NotSupportedException>(() => DynamicSqlBuilderHelper.BuilderSqlQueryCountStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "id", "created_at" },
            Array.Empty<SqlWhereClauseInfoDto>(),
            pageIndex: 1,
            pageSize: 10,
            sortFields: new[] { new SortFieldDto("created_at", false) }));

        Assert.Contains("当前仅支持 PostgreSQL 方言", exception.Message);
    }

    [Fact]
    public void SqlBuilderConfigurer_ResetToDefault_ShouldRestoreFreshOptions()
    {
        var callbackCount = 0;
        SqlBuilderConfigurer.Configure(options =>
        {
            options.Dialect = DatabaseType.SqlServer;
            options.EnableSqlLogging = true;
            options.OnSqlGenerated = (_, _) => callbackCount++;
        });

        DynamicSqlBuilderHelper.BuilderSqlQueryStatementGeneric(
            "users",
            string.Empty,
            new List<string> { "id" },
            new List<SqlWhereClauseInfoDto>());

        Assert.Equal(1, callbackCount);
        Assert.Equal(DatabaseType.SqlServer, SqlBuilderConfigurer.GetCurrentOptions().Dialect);

        SqlBuilderConfigurer.ResetToDefault();

        Assert.Equal(DatabaseType.PostgresSql, SqlBuilderConfigurer.GetCurrentOptions().Dialect);
        Assert.False(SqlBuilderConfigurer.GetCurrentOptions().EnableSqlLogging);
        Assert.Null(SqlBuilderConfigurer.GetCurrentOptions().OnSqlGenerated);
    }

    [Fact]
    public void FieldNameValidator_ShouldRejectInvalidAndDangerousFieldNames()
    {
        Assert.Throws<ArgumentException>(() => FieldNameValidator.ValidateFieldName("user name"));
        Assert.Throws<ArgumentException>(() => FieldNameValidator.ValidateFieldName("name;drop"));
        Assert.Throws<ArgumentException>(() => FieldNameValidator.ValidateFieldName("123name"));
    }
}
