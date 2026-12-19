using Azrng.JSqlParser.Expression;
using Azrng.JSqlParser.Expression.Cnf;
using Azrng.JSqlParser.Expression.Operators.Arithmetic;
using Azrng.JSqlParser.Expression.Operators.Conditional;
using Azrng.JSqlParser.Expression.Operators.Relational;
using Azrng.JSqlParser.Parser;
using Azrng.JSqlParser.Schema;
using Azrng.JSqlParser.Statement.Select;

namespace Azrng.JSqlParser.Util;

/// <summary>
/// Finds all table names referenced in a SQL statement.
/// Implements both IExpressionVisitor and IStatementVisitor to traverse the AST.
/// </summary>
public class TablesNamesFinder : IExpressionVisitor<object?>, Statement.IStatementVisitor<object?>
{
    private readonly HashSet<string> _tables = new();
    private readonly HashSet<string> _tableAliases = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 遍历语句收集表名（内部入口，供 <see cref="StatementExtension.GetTableNames"/> 复用）。
    /// 公开 API 请使用 <c>statement.GetTableNames()</c> 扩展方法。
    /// </summary>
    internal HashSet<string> Traverse(Statement.IStatement statement)
    {
        _tables.Clear();
        _tableAliases.Clear();
        statement.Accept(this);
        return _tables;
    }

    private void AddTable(Table? table)
    {
        if (table != null)
        {
            var name = table.Name;
            if (!string.IsNullOrEmpty(name))
                _tables.Add(name);

            var aliasName = table.Alias?.Name;
            if (!string.IsNullOrEmpty(aliasName))
                _tableAliases.Add(aliasName);
        }
    }

    private void AddColumnQualifier(Table? table)
    {
        if (table == null || string.IsNullOrEmpty(table.Name) || _tableAliases.Contains(table.Name))
            return;

        _tables.Add(table.Name);
    }

    // IExpressionVisitor<object?> implementation
    public object? Visit<S>(NullValue nullValue, S context) => null;
    public object? Visit<S>(LongValue longValue, S context) => null;
    public object? Visit<S>(DoubleValue doubleValue, S context) => null;
    public object? Visit<S>(StringValue stringValue, S context) => null;
    public object? Visit<S>(HexValue hexValue, S context) => null;
    public object? Visit<S>(PassthroughExpression passthroughExpression, S context) => null;
    public object? Visit<S>(JdbcParameter jdbcParameter, S context) => null;
    public object? Visit<S>(JdbcNamedParameter jdbcNamedParameter, S context) => null;

    public object? Visit<S>(Parenthesis parenthesis, S context)
    {
        parenthesis.Expression.Accept(this);
        return null;
    }

    public object? Visit<S>(SignedExpression signedExpression, S context)
    {
        signedExpression.Expression.Accept(this);
        return null;
    }

    public object? Visit<S>(Function function, S context)
    {
        function.Parameters?.Accept(this);
        return null;
    }

    public object? Visit<S>(CaseExpression caseExpression, S context)
    {
        caseExpression.SwitchExpression?.Accept(this);
        caseExpression.ElseExpression?.Accept(this);
        if (caseExpression.WhenClauses != null)
        {
            foreach (var when in caseExpression.WhenClauses)
                when.Accept(this, context);
        }
        return null;
    }

    public object? Visit<S>(WhenClause whenClause, S context)
    {
        whenClause.WhenExpression.Accept(this);
        whenClause.ThenExpression.Accept(this);
        return null;
    }

    // Arithmetic operators
    public object? Visit<S>(Addition addition, S context) => VisitBinary(addition);
    public object? Visit<S>(Division division, S context) => VisitBinary(division);
    public object? Visit<S>(IntegerDivision division, S context) => VisitBinary(division);
    public object? Visit<S>(Multiplication multiplication, S context) => VisitBinary(multiplication);
    public object? Visit<S>(Subtraction subtraction, S context) => VisitBinary(subtraction);
    public object? Visit<S>(Modulo modulo, S context) => VisitBinary(modulo);
    public object? Visit<S>(Concat concat, S context) => VisitBinary(concat);
    public object? Visit<S>(BitwiseAnd bitwiseAnd, S context) => VisitBinary(bitwiseAnd);
    public object? Visit<S>(BitwiseOr bitwiseOr, S context) => VisitBinary(bitwiseOr);
    public object? Visit<S>(BitwiseXor bitwiseXor, S context) => VisitBinary(bitwiseXor);
    public object? Visit<S>(BitwiseLeftShift bitwiseLeftShift, S context) => VisitBinary(bitwiseLeftShift);
    public object? Visit<S>(BitwiseRightShift bitwiseRightShift, S context) => VisitBinary(bitwiseRightShift);

    // Conditional operators
    public object? Visit<S>(AndExpression andExpression, S context) => VisitBinary(andExpression);
    public object? Visit<S>(OrExpression orExpression, S context) => VisitBinary(orExpression);
    public object? Visit<S>(XorExpression xorExpression, S context) => VisitBinary(xorExpression);
    public object? Visit<S>(NotExpression notExpression, S context)
    {
        notExpression.Expression.Accept(this);
        return null;
    }

    // Relational operators
    public object? Visit<S>(EqualsTo equalsTo, S context) => VisitBinary(equalsTo);
    public object? Visit<S>(NotEqualsTo notEqualsTo, S context) => VisitBinary(notEqualsTo);
    public object? Visit<S>(GreaterThan greaterThan, S context) => VisitBinary(greaterThan);
    public object? Visit<S>(GreaterThanEquals greaterThanEquals, S context) => VisitBinary(greaterThanEquals);
    public object? Visit<S>(MinorThan minorThan, S context) => VisitBinary(minorThan);
    public object? Visit<S>(MinorThanEquals minorThanEquals, S context) => VisitBinary(minorThanEquals);

    public object? Visit<S>(Between between, S context)
    {
        between.LeftExpression.Accept(this);
        between.BetweenExpressionStart.Accept(this);
        between.BetweenExpressionEnd.Accept(this);
        return null;
    }

    public object? Visit<S>(InExpression inExpression, S context)
    {
        inExpression.LeftExpression.Accept(this);
        if (inExpression.RightExpression != null)
            inExpression.RightExpression.Accept(this);
        return null;
    }

    public object? Visit<S>(IsNullExpression isNullExpression, S context)
    {
        isNullExpression.LeftExpression.Accept(this);
        return null;
    }

    public object? Visit<S>(IsBooleanExpression isBooleanExpression, S context)
    {
        isBooleanExpression.LeftExpression.Accept(this);
        return null;
    }

    public object? Visit<S>(IsDistinctExpression isDistinctExpression, S context)
    {
        isDistinctExpression.LeftExpression.Accept(this);
        isDistinctExpression.RightExpression.Accept(this);
        return null;
    }

    public object? Visit<S>(LikeExpression likeExpression, S context) => VisitBinary(likeExpression);

    public object? Visit<S>(ExistsExpression existsExpression, S context)
    {
        if (existsExpression.RightExpression != null)
            existsExpression.RightExpression.Accept(this);
        return null;
    }

    public object? Visit<S>(FullTextSearch fullTextSearch, S context) => null;
    public object? Visit<S>(JsonOperator jsonOperator, S context) => VisitBinary(jsonOperator);
    public object? Visit<S>(DoubleAnd doubleAnd, S context) => VisitBinary(doubleAnd);
    public object? Visit<S>(Contains contains, S context) => VisitBinary(contains);
    public object? Visit<S>(ContainedBy containedBy, S context) => VisitBinary(containedBy);
    public object? Visit<S>(Matches matches, S context) => VisitBinary(matches);
    public object? Visit<S>(RegExpMatchOperator regExpMatchOperator, S context) => VisitBinary(regExpMatchOperator);
    public object? Visit<S>(MemberOfExpression memberOfExpression, S context)
    {
        memberOfExpression.LeftExpression.Accept(this);
        memberOfExpression.RightExpression.Accept(this);
        return null;
    }

    public object? Visit<S>(OverlapsCondition overlapsCondition, S context)
    {
        overlapsCondition.LeftExpression.Accept(this, context);
        overlapsCondition.RightExpression.Accept(this, context);
        return null;
    }

    public object? Visit<S>(Column column, S context)
    {
        AddColumnQualifier(column.Table);
        return null;
    }

    public object? Visit<S>(AllColumns allColumns, S context) => null;
    public object? Visit<S>(AllTableColumns allTableColumns, S context)
    {
        AddColumnQualifier(allTableColumns.Table);
        return null;
    }

    public object? Visit<S>(CastExpression castExpression, S context)
    {
        castExpression.Expression.Accept(this);
        return null;
    }

    public object? Visit<S>(AnalyticExpression analyticExpression, S context)
    {
        analyticExpression.Expression?.Accept(this);
        analyticExpression.Offset?.Accept(this);
        analyticExpression.DefaultValue?.Accept(this);
        return null;
    }

    public object? Visit<S>(ExtractExpression extractExpression, S context)
    {
        extractExpression.Expression.Accept(this);
        return null;
    }

    public object? Visit<S>(IntervalExpression intervalExpression, S context)
    {
        intervalExpression.Expression?.Accept(this);
        return null;
    }

    public object? Visit<S>(LambdaExpression lambdaExpression, S context)
    {
        lambdaExpression.Expression?.Accept(this);
        return null;
    }

    public object? Visit<S>(StructType structType, S context) => null;
    public object? Visit<S>(ExcludesExpression excludesExpression, S context)
    {
        excludesExpression.LeftExpression?.Accept(this);
        excludesExpression.RightExpression?.Accept(this);
        return null;
    }

    public object? Visit<S>(IncludesExpression includesExpression, S context)
    {
        includesExpression.LeftExpression?.Accept(this);
        includesExpression.RightExpression?.Accept(this);
        return null;
    }

    // JSqlParser 5.1 new expressions
    public object? Visit<S>(BooleanValue booleanValue, S context) => null;
    public object? Visit<S>(DateTimeLiteralExpression dateTimeLiteralExpression, S context) => null;
    public object? Visit<S>(ConnectByPriorOperator connectByPriorOperator, S context) { connectByPriorOperator.Expression?.Accept(this); return null; }
    public object? Visit<S>(ConnectByRootOperator connectByRootOperator, S context) { connectByRootOperator.Expression?.Accept(this); return null; }
    public object? Visit<S>(HighExpression highExpression, S context) { highExpression.Expression?.Accept(this); return null; }
    public object? Visit<S>(LowExpression lowExpression, S context) { lowExpression.Expression?.Accept(this); return null; }
    public object? Visit<S>(Inverse inverse, S context) { inverse.Expression?.Accept(this); return null; }
    public object? Visit<S>(CosineSimilarity cosineSimilarity, S context) => VisitBinary(cosineSimilarity);
    public object? Visit<S>(GeometryDistance geometryDistance, S context) => VisitBinary(geometryDistance);
    public object? Visit<S>(RangeExpression rangeExpression, S context)
    {
        rangeExpression.StartExpression?.Accept(this);
        rangeExpression.EndExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(TimeKeyExpression timeKeyExpression, S context) => null;
    public object? Visit<S>(TranscodingFunction transcodingFunction, S context)
    {
        transcodingFunction.Expression?.Accept(this);
        return null;
    }
    public object? Visit<S>(JsonFunction jsonFunction, S context)
    {
        foreach (var kvp in jsonFunction.KeyValuePairs)
        {
            if (kvp.Key is Expression.IExpression ke) ke.Accept(this);
            if (kvp.Value is Expression.IExpression ve) ve.Accept(this);
        }
        foreach (var expr in jsonFunction.Expressions)
        {
            expr.Expression?.Accept(this);
        }
        foreach (var expr in jsonFunction.PassingExpressions)
        {
            expr.Accept(this);
        }
        jsonFunction.InputExpression?.Expression?.Accept(this);
        jsonFunction.JsonPathExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(JsonAggregateFunction jsonAggregateFunction, S context)
    {
        jsonAggregateFunction.Value?.Accept(this);
        jsonAggregateFunction.AggregateExpression?.Accept(this);
        jsonAggregateFunction.FilterExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(Plus plus, S context) => VisitBinary(plus);
    public object? Visit<S>(PriorTo priorTo, S context) => VisitBinary(priorTo);

    // JSqlParser 5.2 new expressions
    public object? Visit<S>(IsUnknownExpression isUnknownExpression, S context) { isUnknownExpression.LeftExpression?.Accept(this); return null; }
    public object? Visit<S>(Statement.Select.FunctionAllColumns functionAllColumns, S context) => null;

    object? IExpressionVisitor<object?>.Visit<S>(Azrng.JSqlParser.Statement.Select.Select select, S context)
    {
        // Delegate to IStatementVisitor logic to traverse subquery contents
        ((Statement.IStatementVisitor<object?>)this).Visit(select, context);
        return null;
    }

    // 批 1：以下节点原先由 IExpressionVisitor 接口 default method 提供递归，
    // 接口下沉为纯契约后，直接实现接口的 TablesNamesFinder 必须显式补全。
    // 含子表达式的节点递归（防漏子查询/列引用），纯叶子返回 null。
    public object? Visit<S>(MultiAndExpression multiAndExpression, S context)
    {
        foreach (var expr in multiAndExpression.Expressions) expr.Accept(this);
        return null;
    }
    public object? Visit<S>(ExpressionList expressionList, S context)
    {
        foreach (var expr in expressionList.Expressions) expr.Accept(this);
        return null;
    }
    public object? Visit<S>(RowGetExpression rowGetExpression, S context)
    {
        rowGetExpression.Expression?.Accept(this);
        return null;
    }
    public object? Visit<S>(KeyExpression keyExpression, S context)
    {
        keyExpression.Expression?.Accept(this);
        return null;
    }
    public object? Visit<S>(DateUnitExpression dateUnitExpression, S context) => null;
    public object? Visit<S>(OracleNamedFunctionParameter oracleNamedFunctionParameter, S context)
    {
        oracleNamedFunctionParameter.Expression?.Accept(this);
        return null;
    }
    public object? Visit<S>(PostgresNamedFunctionParameter postgresNamedFunctionParameter, S context)
    {
        postgresNamedFunctionParameter.Expression?.Accept(this);
        return null;
    }
    public object? Visit<S>(OracleHint oracleHint, S context) => null;
    public object? Visit<S>(KeepExpression keepExpression, S context)
    {
        if (keepExpression.OrderByElements != null)
        {
            foreach (var obe in keepExpression.OrderByElements) obe.Expression?.Accept(this);
        }
        return null;
    }
    public object? Visit<S>(TrimFunction trimFunction, S context)
    {
        trimFunction.Expression?.Accept(this);
        trimFunction.FromExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(CollateExpression collateExpression, S context)
    {
        collateExpression.LeftExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(TimezoneExpression timezoneExpression, S context)
    {
        timezoneExpression.LeftExpression?.Accept(this);
        timezoneExpression.TimeZoneExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(NextValExpression nextValExpression, S context) => null;
    public object? Visit<S>(AnyComparisonExpression anyComparisonExpression, S context)
    {
        (anyComparisonExpression.RightExpression ?? anyComparisonExpression.Select)?.Accept(this, context);
        return null;
    }
    public object? Visit<S>(ArrayConstructor arrayConstructor, S context)
    {
        if (arrayConstructor.Expressions?.Expressions != null)
        {
            foreach (var expr in arrayConstructor.Expressions.Expressions) expr.Accept(this);
        }
        return null;
    }
    public object? Visit<S>(ArrayExpression arrayExpression, S context)
    {
        arrayExpression.ObjExpression?.Accept(this);
        arrayExpression.IndexExpression?.Accept(this);
        arrayExpression.StartIndexExpression?.Accept(this);
        arrayExpression.StopIndexExpression?.Accept(this);
        return null;
    }
    public object? Visit<S>(RowConstructor rowConstructor, S context)
    {
        if (rowConstructor.Expressions?.Expressions != null)
        {
            foreach (var expr in rowConstructor.Expressions.Expressions) expr.Accept(this);
        }
        return null;
    }

    private object? VisitBinary(BinaryExpression binaryExpression)
    {
        binaryExpression.LeftExpression.Accept(this);
        binaryExpression.RightExpression.Accept(this);
        return null;
    }

    // IStatementVisitor<object?> implementation
    public object? Visit<S>(Statement.Statements stmts, S context)
    {
        foreach (var stmt in stmts.StatementList)
            stmt.Accept(this);
        return null;
    }

    public object? Visit<S>(Select select, S context)
    {
        if (select.WithItemsList != null)
        {
            foreach (var withItem in select.WithItemsList)
                VisitWithItem(withItem);
        }

        if (select is PlainSelect plainSelect)
            VisitPlainSelect(plainSelect);
        else if (select is SetOperationList setOpList)
            VisitSetOperationList(setOpList);
        else if (select is Statement.Piped.FromQuery fromQuery)
            VisitFromQuery(fromQuery);
        else if (select is Values values)
            VisitValues(values);
        else if (select is TableStatement tableStatement)
        {
            if (tableStatement.Table != null) AddTable(tableStatement.Table);
        }

        // ORDER BY 表达式可能含子查询（如 ORDER BY (SELECT ... FROM t2)），
        // 挂在 Select 基类，对所有 Select 子类统一遍历
        if (select.OrderByElements != null)
        {
            foreach (var ob in select.OrderByElements)
                ob.Expression.Accept(this);
        }
        return null;
    }

    private void VisitWithItem(WithItem withItem)
    {
        if (withItem.Select != null)
            ((Statement.IStatementVisitor<object?>)this).Visit(withItem.Select, (object?)null);
    }

    private void VisitPlainSelect(PlainSelect plainSelect)
    {
        VisitFromItem(plainSelect.FromItem);

        if (plainSelect.Joins != null)
        {
            foreach (var join in plainSelect.Joins)
            {
                VisitFromItem(join.RightItem);
                foreach (var onExpr in join.OnExpressions) onExpr.Accept(this);
            }
        }

        plainSelect.Where?.Accept(this);

        if (plainSelect.SelectItems != null)
        {
            foreach (var item in plainSelect.SelectItems)
                item.Expression.Accept(this);
        }

        // GROUP BY 表达式可能含子查询
        if (plainSelect.GroupBy?.GroupByExpressions != null)
        {
            foreach (var expr in plainSelect.GroupBy.GroupByExpressions)
                expr.Accept(this);
        }

        plainSelect.Having?.Accept(this);

        // QUALIFY（Snowflake/Teradata）过滤表达式可能含子查询
        plainSelect.Qualify?.Accept(this);
    }

    private void VisitSetOperationList(SetOperationList setOpList)
    {
        foreach (var s in setOpList.Selects)
            ((Statement.IStatementVisitor<object?>)this).Visit(s, (object?)null);
    }

    private void VisitFromQuery(Statement.Piped.FromQuery fromQuery)
    {
        VisitFromItem(fromQuery.IFromItem);

        if (fromQuery.Joins != null)
        {
            foreach (var join in fromQuery.Joins)
            {
                VisitFromItem(join.RightItem);
                foreach (var onExpr in join.OnExpressions) onExpr.Accept(this);
            }
        }

        foreach (var op in fromQuery.PipeOperators)
        {
            if (op is Statement.Piped.JoinPipeOperator joinOp && joinOp.Join.RightItem is Table pipeJoinTable)
                AddTable(pipeJoinTable);
        }

        // FROM-first 的尾部保留原文，使用同一解析器补回其中的子查询和来源表。
        var tail = SqlParser.ParseNullable(fromQuery.SelectBodyText ?? string.Empty);
        if (tail != null)
            tail.Accept(this);
    }

    private void VisitValues(Values values)
    {
        foreach (var row in values.Rows)
        {
            foreach (var expr in row.Expressions)
                expr.Accept(this);
        }
    }

    private void VisitFromItem(IFromItem? fromItem)
    {
        if (fromItem is Table table)
        {
            AddTable(table);
        }
        else if (fromItem is ParenthesedSelect parenthesedSelect)
        {
            // LateralSubSelect 继承 ParenthesedSelect，一并覆盖
            ((Statement.IStatementVisitor<object?>)this).Visit(parenthesedSelect.Select, (object?)null);
        }
        else if (fromItem is Values values)
        {
            VisitValues(values);
        }
        else if (fromItem is TableFunction tableFunction)
        {
            // FROM generate_series(...) 等，遍历函数参数内的列引用
            tableFunction.Function.Parameters?.Accept(this);
        }
        else if (fromItem is JsonTable jsonTable)
        {
            jsonTable.JsonExpression?.Accept(this);
        }
        else if (fromItem is MatchRecognize matchRecognize)
        {
            VisitFromItem(matchRecognize.Input);
            if (matchRecognize.PartitionKeys != null)
                foreach (var expression in matchRecognize.PartitionKeys) expression.Accept(this);
            if (matchRecognize.OrderByElements != null)
                foreach (var orderBy in matchRecognize.OrderByElements) orderBy.Expression.Accept(this);
            if (matchRecognize.Measures != null)
                foreach (var item in matchRecognize.Measures) item.Expression.Accept(this);
            if (matchRecognize.Defines != null)
                foreach (var define in matchRecognize.Defines) define.Expression?.Accept(this);
        }
    }

    public object? Visit<S>(Statement.Insert.Insert insert, S context)
    {
        AddTable(insert.Table);
        if (insert.Select != null)
            ((Statement.IStatementVisitor<object?>)this).Visit(insert.Select, (object?)null);

        // INSERT INTO t VALUES ((SELECT ... FROM t2), ...) — VALUES 项可能含子查询
        if (insert.ValuesItems != null)
        {
            foreach (var row in insert.ValuesItems)
                foreach (var expr in row.Expressions) expr.Accept(this);
        }

        // ON DUPLICATE KEY UPDATE / SET 赋值右值可能含子查询
        VisitUpdateSetList(insert.DuplicateUpdateSets);
        VisitUpdateSetList(insert.SetUpdateSets);
        insert.DuplicateUpdateWhereExpression?.Accept(this);

        return null;
    }

    private void VisitUpdateSetList(System.Collections.Generic.List<Statement.Update.UpdateSet>? sets)
    {
        if (sets == null) return;
        foreach (var us in sets)
            foreach (var val in us.Values) val.Accept(this);
    }

    public object? Visit<S>(Statement.Insert.MultiInsert multiInsert, S context)
    {
        foreach (var branch in multiInsert.Branches)
        {
            branch.WhenCondition?.Accept(this);
            foreach (var clause in branch.Clauses)
            {
                AddTable(clause.Table);
                if (clause.Select != null)
                    ((Statement.IStatementVisitor<object?>)this).Visit(clause.Select, (object?)null);
            }
        }
        if (multiInsert.Select != null)
            ((Statement.IStatementVisitor<object?>)this).Visit(multiInsert.Select, (object?)null);
        return null;
    }

    public object? Visit<S>(Statement.Update.Update update, S context)
    {
        AddTable(update.Table);

        // UPDATE a JOIN b SET ... — JOIN 右侧表
        if (update.Joins != null)
        {
            foreach (var join in update.Joins)
            {
                VisitFromItem(join.RightItem);
                foreach (var onExpr in join.OnExpressions) onExpr.Accept(this);
            }
        }

        // SET x = (SELECT ... FROM t2) — 赋值右值可能含子查询
        if (update.UpdateSets != null)
        {
            foreach (var us in update.UpdateSets)
            {
                foreach (var val in us.Values) val.Accept(this);
            }
        }

        update.Where?.Accept(this);
        return null;
    }

    public object? Visit<S>(Statement.Delete.Delete delete, S context)
    {
        AddTable(delete.Table);
        if (delete.UsingItems != null)
        {
            foreach (var fromItem in delete.UsingItems)
            {
                VisitFromItem(fromItem);
            }
        }
        delete.Where?.Accept(this);
        return null;
    }

    public object? Visit<S>(Statement.Merge.Merge merge, S context)
    {
        AddTable(merge.Table);

        // USING 源表/子查询
        if (merge.SourceTable != null)
            VisitFromItem(merge.SourceTable);

        merge.OnCondition?.Accept(this);

        // WHEN 子句：UPDATE 赋值右值 / INSERT VALUES / AND 条件均可能含子查询
        if (merge.Operations != null)
        {
            foreach (var op in merge.Operations)
            {
                op.Condition?.Accept(this);
                if (op is Statement.Merge.MergeUpdate mu)
                {
                    foreach (var us in mu.UpdateSets)
                        foreach (var val in us.Values) val.Accept(this);
                }
                else if (op is Statement.Merge.MergeInsert mi)
                {
                    if (mi.Values != null)
                        foreach (var val in mi.Values) val.Accept(this);
                }
            }
        }
        return null;
    }

    public object? Visit<S>(Statement.CreateTable.CreateTable createTable, S context)
    {
        AddTable(createTable.Table);
        return null;
    }

    public object? Visit<S>(Statement.CreateView.CreateView createView, S context)
    {
        AddTable(createView.View);
        if (createView.Select != null)
            ((Statement.IStatementVisitor<object?>)this).Visit(createView.Select, (object?)null);
        return null;
    }

    public object? Visit<S>(Statement.CreateIndex.CreateIndex createIndex, S context)
    {
        AddTable(createIndex.Table);
        return null;
    }

    public object? Visit<S>(Statement.Alter.Alter alter, S context)
    {
        AddTable(alter.Table);
        return null;
    }

    public object? Visit<S>(Statement.Alter.RenameTableStatement rename, S context)
    {
        foreach (var pair in rename.TableNames)
        {
            AddTable(pair.Key);
            AddTable(pair.Value);
        }
        return null;
    }

    public object? Visit<S>(Statement.Analyze.Analyze analyze, S context) { AddTable(analyze.Table); return null; }
    public object? Visit<S>(Statement.Comment.Comment comment, S context) { if (comment.Table != null) AddTable(comment.Table); return null; }
    public object? Visit<S>(Statement.Execute.Execute execute, S context) => null;
    public object? Visit<S>(Statement.PurgeStatement purge, S context) { if (purge.Table != null) AddTable(purge.Table); return null; }
    public object? Visit<S>(Statement.Alter.AlterView alterView, S context) { AddTable(alterView.View); return null; }
    public object? Visit<S>(Statement.Alter.AlterSession alterSession, S context) => null;
    public object? Visit<S>(Statement.Alter.AlterSystemStatement alterSystem, S context) => null;
    public object? Visit<S>(Statement.Alter.AlterSequence alterSequence, S context) { if (alterSequence.Sequence != null) AddTable(new Table { Name = alterSequence.Sequence.Name, SchemaName = alterSequence.Sequence.SchemaName }); return null; }
    public object? Visit<S>(Statement.Create.Synonym.CreateSynonym createSynonym, S context) => null;
    public object? Visit<S>(Statement.Block block, S context) { if (block.Statements?.StatementList != null) foreach (var s in block.Statements.StatementList) s.Accept(this); return null; }
    public object? Visit<S>(Statement.DeclareStatement declare, S context) => null;
    public object? Visit<S>(Statement.IfElseStatement ifElse, S context) { ifElse.IfStatement?.Accept(this); ifElse.ElseStatement?.Accept(this); return null; }
    public object? Visit<S>(Statement.Create.Function.CreateFunction createFunction, S context) => null;
    public object? Visit<S>(Statement.Create.Procedure.CreateProcedure createProcedure, S context) => null;

    public object? Visit<S>(Statement.Drop.Drop drop, S context)
    {
        if (drop.NameList is { Count: > 0 })
        {
            foreach (var t in drop.NameList) AddTable(t);
        }
        else
        {
            AddTable(drop.Name);
        }
        if (drop.On != null) AddTable(drop.On);
        return null;
    }

    public object? Visit<S>(Statement.Truncate.Truncate truncate, S context)
    {
        AddTable(truncate.Table);
        return null;
    }

    public object? Visit<S>(Statement.CommitStatement commitStatement, S context) => null;
    public object? Visit<S>(Statement.RollbackStatement rollbackStatement, S context) => null;
    public object? Visit<S>(Statement.SavepointStatement savepointStatement, S context) => null;
    public object? Visit<S>(Statement.UseStatement use, S context) => null;
    public object? Visit<S>(Statement.SetStatement set, S context)
    {
        // #2605 SET IDENTITY_INSERT t ON|OFF 的结构化表目标
        if (set.IdentityInsertTable != null) AddTable(set.IdentityInsertTable);
        return null;
    }
    public object? Visit<S>(Statement.ResetStatement reset, S context) => null;
    public object? Visit<S>(Statement.ShowStatement show, S context) => null;
    public object? Visit<S>(Statement.Show.ShowColumnsStatement showColumns, S context) { if (showColumns.Table != null) AddTable(showColumns.Table); return null; }
    public object? Visit<S>(Statement.Show.ShowIndexStatement showIndex, S context) { if (showIndex.Table != null) AddTable(showIndex.Table); return null; }
    public object? Visit<S>(Statement.Show.ShowTablesStatement showTables, S context) => null;
    public object? Visit<S>(Statement.DescribeStatement describe, S context) => null;
    public object? Visit<S>(Statement.ExplainStatement explain, S context) => null;
    public object? Visit<S>(Statement.GrantStatement grant, S context)
    {
        AddTable(grant.Table);
        return null;
    }
    public object? Visit<S>(Statement.UnsupportedStatement unsupportedStatement, S context) => null;

    // T149 新表达式（三元条件 / COLUMNS 变换）
    public object? Visit<S>(Expression.TernaryExpression ternaryExpression, S context)
    {
        ternaryExpression.Condition.Accept(this);
        ternaryExpression.ThenExpression.Accept(this);
        ternaryExpression.ElseExpression.Accept(this);
        return null;
    }
    public object? Visit<S>(Expression.ColumnsExpression columnsExpression, S context)
    {
        columnsExpression.Pattern.Accept(this);
        foreach (var apply in columnsExpression.GetAllApplyExpressions())
            apply.Accept(this);
        foreach (var item in columnsExpression.GetAllReplaceItems())
            item.Expression.Accept(this);
        return null;
    }

    // ─── T149 批次A/C/D 新语句 ───
    public object? Visit<S>(Statement.Create.Role.CreateRole createRole, S context) => null;
    public object? Visit<S>(Statement.Create.Domain.CreateDomain createDomain, S context) => null;
    public object? Visit<S>(Statement.Create.Extension.CreateExtension createExtension, S context) => null;
    public object? Visit<S>(Statement.Create.Publication.CreatePublication createPublication, S context)
    {
        if (createPublication.Tables != null)
            foreach (var t in createPublication.Tables) AddTable(t);
        return null;
    }
    public object? Visit<S>(Statement.Create.Subscription.CreateSubscription createSubscription, S context) => null;
    public object? Visit<S>(Statement.Create.Trigger.CreateTrigger createTrigger, S context)
    {
        if (createTrigger.Table != null) AddTable(createTrigger.Table);
        createTrigger.Body?.Accept(this);
        return null;
    }
    public object? Visit<S>(Statement.Create.Event.CreateEvent createEvent, S context)
    {
        createEvent.Body?.Accept(this);
        return null;
    }
    public object? Visit<S>(Statement.DoStatement doStatement, S context) => null;
    public object? Visit<S>(Statement.Export.ExportData exportData, S context)
    {
        ((Statement.IStatementVisitor<object?>)this).Visit(exportData.Select!, (object?)null);
        return null;
    }
    public object? Visit<S>(Statement.LoadDataStatement loadData, S context) => null;
    public object? Visit<S>(Statement.AssertStatement assert, S context) => null;
    public object? Visit<S>(Statement.DuckDb.CopyStatement copy, S context) => null;
    public object? Visit<S>(Statement.DuckDb.AttachStatement attach, S context) => null;
    public object? Visit<S>(Statement.DuckDb.PragmaStatement pragma, S context) => null;
    public object? Visit<S>(Statement.Create.Macro.CreateMacro createMacro, S context) => null;

    // JSqlParser 5.1 - Parenthesized DML for CTEs
    public object? Visit<S>(Statement.Select.ParenthesedInsert parenthesedInsert, S context)
    {
        if (parenthesedInsert.Insert != null)
            ((Statement.IStatementVisitor<object?>)this).Visit(parenthesedInsert.Insert, (object?)null);
        return null;
    }
    public object? Visit<S>(Statement.Select.ParenthesedUpdate parenthesedUpdate, S context) { ((Statement.IStatementVisitor<object?>)this).Visit(parenthesedUpdate.Update, (object?)null); return null; }
    public object? Visit<S>(Statement.Select.ParenthesedDelete parenthesedDelete, S context) { ((Statement.IStatementVisitor<object?>)this).Visit(parenthesedDelete.Delete, (object?)null); return null; }

    // JSqlParser 5.4
    public object? Visit<S>(Statement.SessionStatement sessionStatement, S context) => null;

    // JSqlParser 5.4+ - LOCK TABLE
    public object? Visit<S>(Statement.Lock.LockStatement lockStatement, S context)
    {
        AddTable(lockStatement.Table);
        return null;
    }

    // JSqlParser 5.4+ - CREATE POLICY (PostgreSQL RLS)
    public object? Visit<S>(Statement.Create.Policy.CreatePolicy createPolicy, S context)
    {
        AddTable(createPolicy.Table);
        return null;
    }

    // JSqlParser 5.4+ - CREATE SEQUENCE
    public object? Visit<S>(Statement.Create.Sequence.CreateSequence createSequence, S context) => null;

    public object? Visit<S>(Statement.Create.Schema.CreateSchema createSchema, S context) => null;

    public object? Visit<S>(Statement.Create.Database.CreateDatabase createDatabase, S context) => null;

    public object? Visit<S>(Statement.Refresh.RefreshMaterializedViewStatement refreshMaterializedView, S context)
    {
        if (refreshMaterializedView.View != null) AddTable(refreshMaterializedView.View);
        return null;
    }

    public object? Visit<S>(Statement.Insert.UpsertStatement upsert, S context)
    {
        if (upsert.Table != null) AddTable(upsert.Table);
        return null;
    }

    public object? Visit<S>(Statement.BeginTransactionStatement beginTransaction, S context) => null;

    public object? Visit<S>(Statement.Select.TableStatement tableStatement, S context)
    {
        if (tableStatement.Table != null) _tables.Add(tableStatement.Table.Name);
        return null;
    }

    public object? Visit<S>(Statement.Export.ExportStatement export, S context)
    {
        if (export.Table != null) _tables.Add(export.Table.Name);
        return null;
    }

    public object? Visit<S>(Statement.Import.ImportStatement import, S context)
    {
        if (import.Table != null) _tables.Add(import.Table.Name);
        return null;
    }
}
