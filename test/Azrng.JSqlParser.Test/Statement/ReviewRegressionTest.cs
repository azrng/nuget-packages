using Azrng.JSqlParser.Expression;
using Azrng.JSqlParser.Parser;
using Azrng.JSqlParser.Schema;
using Azrng.JSqlParser.Statement;
using Azrng.JSqlParser.Statement.Create.Event;
using Azrng.JSqlParser.Statement.Create.Extension;
using Azrng.JSqlParser.Statement.Select;

namespace Azrng.JSqlParser.Test.Statement;

/// <summary>
/// 审查问题回归测试，锁定语法边界和公开遍历 API 的行为。
/// </summary>
public class ReviewRegressionTest
{
    [Theory]
    [InlineData("CREATE EXTENSION ext WITH VERSION '1.2'", "'1.2'")]
    [InlineData("CREATE EXTENSION ext WITH SCHEMA public VERSION '1.2' CASCADE", "'1.2'")]
    [InlineData("CREATE EXTENSION ext WITH VERSION v1", "v1")]
    public void CreateExtension_VersionOption_ShouldParseAndRoundTrip(string sql, string value)
    {
        var statement = Assert.IsType<CreateExtension>(SqlParser.Parse(sql));
        var option = Assert.Single(statement.Options!, item => item.Kind == ExtensionOptionKind.Version);

        Assert.Equal(value, option.Value);
        Assert.Equal(sql, statement.ToString());
    }

    [Fact]
    public void VersionKeyword_ShouldRemainUsableAsIdentifier()
    {
        var statement = Assert.IsType<PlainSelect>(SqlParser.Parse("SELECT version FROM t"));

        Assert.Equal("version", Assert.IsType<Column>(statement.SelectItems![0].Expression).ColumnName);
    }

    [Theory]
    [InlineData("WITH FILL TO 10", null, "10", null, null)]
    [InlineData("WITH FILL STEP 2", null, null, "2", null)]
    [InlineData("WITH FILL STALENESS 3", null, null, null, "3")]
    [InlineData("WITH FILL TO 10 STALENESS 3", null, "10", null, "3")]
    [InlineData("WITH FILL FROM 1 STALENESS 3", "1", null, null, "3")]
    [InlineData("WITH FILL FROM 1 TO 10 STEP 2 STALENESS 3", "1", "10", "2", "3")]
    public void WithFill_OptionalClauses_ShouldKeepTheirFields(
        string fillSql, string? from, string? to, string? step, string? staleness)
    {
        var sql = $"SELECT a FROM t ORDER BY a {fillSql}";
        var statement = Assert.IsType<PlainSelect>(SqlParser.Parse(sql));
        var fill = statement.OrderByElements![0].WithFill;
        Assert.NotNull(fill);

        Assert.Equal(from, fill!.From?.ToString());
        Assert.Equal(to, fill.To?.ToString());
        Assert.Equal(step, fill.Step?.ToString());
        Assert.Equal(staleness, fill.Staleness?.ToString());
    }

    [Theory]
    [InlineData("CREATE ROLE role1", "CreateRole")]
    [InlineData("CREATE DOMAIN domain1 AS TEXT", "CreateDomain")]
    [InlineData("CREATE EXTENSION ext1", "CreateExtension")]
    [InlineData("CREATE PUBLICATION pub1", "CreatePublication")]
    [InlineData("CREATE SUBSCRIPTION sub1 CONNECTION 'host=x' PUBLICATION pub1", "CreateSubscription")]
    [InlineData("CREATE TRIGGER trg AFTER INSERT ON t FOR EACH ROW INSERT INTO log VALUES (1)", "CreateTrigger")]
    [InlineData("CREATE EVENT ev ON SCHEDULE EVERY 1 HOUR DO SELECT 1", "CreateEvent")]
    [InlineData("DO LANGUAGE plpgsql $$ BEGIN RETURN 1; END $$", "DoStatement")]
    [InlineData("EXPORT DATA OPTIONS(uri = 'gs://bucket/x.csv') AS SELECT * FROM t", "ExportData")]
    [InlineData("LOAD DATA OVERWRITE INTO TABLE t FROM FILES(format = 'CSV', uris = ['gs://b/*'])", "LoadDataStatement")]
    [InlineData("ASSERT x > 0 AS 'message'", "AssertStatement")]
    [InlineData("COPY t TO 'file.csv'", "CopyStatement")]
    [InlineData("ATTACH 'db.db' AS mydb", "AttachStatement")]
    [InlineData("PRAGMA memory_limit = '1GB'", "PragmaStatement")]
    [InlineData("CREATE MACRO add(a, b) AS a + b", "CreateMacro")]
    public void Descendants_ShouldIncludeT149StatementRoot(string sql, string typeName)
    {
        var statement = SqlParser.Parse(sql)!;

        Assert.Contains(statement.Descendants<IStatement>(), item => item.GetType().Name == typeName);
    }

    [Fact]
    public void Descendants_CreateEvent_ShouldIncludeRootAndBody()
    {
        var statement = Assert.IsType<CreateEvent>(
            SqlParser.Parse("CREATE EVENT ev ON SCHEDULE EVERY 1 HOUR DO SELECT 1"));

        Assert.Single(statement.Descendants<CreateEvent>());
        Assert.Single(statement.Descendants<Select>());
    }

    [Fact]
    public void ColumnsReplace_ShouldParticipateInExpressionTraversal()
    {
        var statement = Assert.IsType<PlainSelect>(
            SqlParser.Parse("SELECT COLUMNS('x') REPLACE t.col AS c FROM base"));
        var expression = Assert.IsType<ColumnsExpression>(statement.SelectItems![0].Expression);

        Assert.Contains(expression.Descendants<Column>(), column => column.ColumnName == "col");
        Assert.Contains("t", statement.GetTableNames());
    }

    [Fact]
    public void ColumnsTransformers_ShouldPreserveOrderAndRepeatedKinds()
    {
        const string sql = "SELECT COLUMNS('x') APPLY lower APPLY upper EXCEPT (a) EXCEPT (b) FROM t";
        var statement = Assert.IsType<PlainSelect>(SqlParser.Parse(sql));

        Assert.Equal(sql, statement.ToString());
    }

    [Fact]
    public void MatchRecognize_ShouldExposeInputTableToExtractors()
    {
        var statement = SqlParser.Parse("SELECT * FROM trades MATCH_RECOGNIZE (PATTERN (A))")!;

        Assert.Contains("trades", statement.GetTableNames());
        Assert.Contains(statement.GetTableReferences(), reference => reference.Name == "trades");
    }

    [Fact]
    public void FromFirstTail_ShouldExposeSubqueryTablesToExtractors()
    {
        var statement = SqlParser.Parse("FROM t SELECT * WHERE x IN (SELECT y FROM u)")!;

        Assert.Contains("t", statement.GetTableNames());
        Assert.Contains("u", statement.GetTableNames());
        Assert.Contains(statement.GetTableReferences(), reference => reference.Name == "t");
    }
}
