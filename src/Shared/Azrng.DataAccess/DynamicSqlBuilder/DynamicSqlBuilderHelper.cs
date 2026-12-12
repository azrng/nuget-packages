using Azrng.Database.DynamicSqlBuilder.Model;
using Azrng.Database.DynamicSqlBuilder.Services;
using Azrng.Database.DynamicSqlBuilder.SqlOperation;
using Azrng.Database.DynamicSqlBuilder.Validation;
using Dapper;
using System.Diagnostics;
using System.Text;

namespace Azrng.Database.DynamicSqlBuilder;

public static class DynamicSqlBuilderHelper
{
    /// <summary>
    /// 生成参数化查询或计数 SQL。必要条件仅接受可信 SQL 片段，外部值应通过条件列表绑定。
    /// </summary>
    /// <returns>SQL语句和DynamicParameters对象</returns>
    public static (string Sql, DynamicParameters Parameters) BuilderSqlQueryStatementGeneric(
        string tableName,
        string necessaryCondition,
        List<string> queryResultFields,
        List<SqlWhereClauseInfoDto>? sqlWhereClauses,
        List<InOperatorFieldDto>? inOperatorFields = null,
        List<NotInOperatorFieldDto>? notInOperatorFields = null,
        int? pageIndex = null,
        int? pageSize = null,
        List<SortFieldDto>? sortFields = null,
        bool isQueryTotalCount = false)
    {
        var parameters = new DynamicParameters();
        var whereSql = BuildWhereSql(tableName, necessaryCondition, queryResultFields, sqlWhereClauses,
            inOperatorFields, notInOperatorFields, sortFields, parameters);
        var sql = isQueryTotalCount
            ? $"SELECT COUNT(1) FROM {tableName} {whereSql}"
            : BuildQuerySql(tableName, queryResultFields, whereSql, pageIndex, pageSize, sortFields);

        NotifySqlGenerated(sql, parameters);
        return (sql, parameters);
    }

    /// <summary>
    /// 创建SQL查询语句 (参数化查询 - 分页查询)
    /// </summary>
    /// <param name="tableName">表名称</param>
    /// <param name="necessaryCondition">可信的固定 SQL 条件，以 WHERE、AND 或 OR 开头。无固定条件时传入空字符串。</param>
    /// <param name="queryResultFields">查询的结果列</param>
    /// <param name="sqlWhereClauses">SQLWhere条件子句列信息集合</param>
    /// <param name="inOperatorFields">in 查询的列筛选</param>
    /// <param name="notInOperatorFields">not in 查询的列筛选</param>
    /// <param name="pageIndex">当前页码</param>
    /// <param name="pageSize">每页数量</param>
    /// <param name="sortFields">需要排序的字段列</param>
    /// <returns>查询行sql、查询总条数SQL、DynamicParameters对象</returns>
    public static (string QuerySql, string CountSql, DynamicParameters Parameters) BuilderSqlQueryCountStatementGeneric(
        string tableName,
        string necessaryCondition,
        List<string> queryResultFields,
        IReadOnlyCollection<SqlWhereClauseInfoDto>? sqlWhereClauses,
        List<InOperatorFieldDto>? inOperatorFields = null,
        List<NotInOperatorFieldDto>? notInOperatorFields = null,
        int? pageIndex = null,
        int? pageSize = null,
        IReadOnlyCollection<SortFieldDto>? sortFields = null)
    {
        var parameters = new DynamicParameters();
        var whereSql = BuildWhereSql(tableName, necessaryCondition, queryResultFields, sqlWhereClauses,
            inOperatorFields, notInOperatorFields, sortFields, parameters);
        var countSql = $"SELECT COUNT(1) FROM {tableName} {whereSql}";
        var querySql = BuildQuerySql(tableName, queryResultFields, whereSql, pageIndex, pageSize, sortFields);

        NotifySqlGenerated(querySql, parameters);
        NotifySqlGenerated(countSql, parameters);
        return (querySql, countSql, parameters);
    }

    private static string BuildWhereSql(
        string tableName,
        string necessaryCondition,
        List<string> queryResultFields,
        IEnumerable<SqlWhereClauseInfoDto>? sqlWhereClauses,
        List<InOperatorFieldDto>? inOperatorFields,
        List<NotInOperatorFieldDto>? notInOperatorFields,
        IEnumerable<SortFieldDto>? sortFields,
        DynamicParameters parameters)
    {
        ValidateBuilderInputs(tableName, queryResultFields, inOperatorFields, notInOperatorFields, sortFields);

        var initialCondition = SqlBuilderInputValidator.NormalizeNecessaryCondition(necessaryCondition);
        var conditions = SqlWhereClauseHelper.BuildConditions(sqlWhereClauses ?? [], parameters,
            SqlBuilderConfigurer.GetCurrentOptions().EnableFieldNameValidation, initialCondition);

        // 没有前置条件时，首个 OR 不能与恒真条件拼接，否则会返回所有行。
        var whereSql = conditions.Length > 0 ? $"WHERE {conditions}" : "WHERE 1=1";

        if (inOperatorFields is { Count: > 0 })
        {
            whereSql += SpecialHandlerInOperator(inOperatorFields, MatchOperator.In, parameters);
        }

        if (notInOperatorFields is { Count: > 0 })
        {
            whereSql += SpecialHandlerNotInOperator(notInOperatorFields, MatchOperator.NotIn, parameters);
        }

        return whereSql;
    }

    private static string BuildQuerySql(
        string tableName, List<string> queryResultFields, string whereSql,
        int? pageIndex, int? pageSize, IEnumerable<SortFieldDto>? sortFields)
    {
        var sql = $"SELECT {string.Join(",", queryResultFields)} FROM {tableName} {whereSql}";
        var orderByClause = GetOrderByClause(sortFields);
        if (pageIndex.HasValue && pageSize.HasValue)
        {
            return SqlDialectService.GetPagingSql(sql, pageIndex.Value, pageSize.Value, orderByClause,
                SqlBuilderConfigurer.GetCurrentOptions().Dialect);
        }

        return orderByClause.Length == 0 ? sql : $"{sql}{SqlConstant.SortOperatorOrderBy}{orderByClause}";
    }

    private static string SpecialHandlerInOperator(
        IEnumerable<InOperatorFieldDto> inOperatorFields,
        MatchOperator matchOperator,
        DynamicParameters parameters)
    {
        var sqlBuilder = new StringBuilder();
        foreach (var inOperatorField in inOperatorFields)
        {
            if (inOperatorField.Ids.Any())
            {
                var sqlOperation = SqlOperationFactory.CreateSqlOperation(matchOperator);
                var sqlResult = sqlOperation.GetSqlSentenceResult(inOperatorField.Field, inOperatorField.Ids, parameters, inOperatorField.ValueType);
                sqlBuilder.Append($" {SqlConstant.LogicalOperatorAnd} {sqlResult}");
            }
            else
            {
                sqlBuilder.Append($" {SqlConstant.LogicalOperatorAnd} 1=2 ");
            }
        }

        return sqlBuilder.ToString();
    }

    private static string SpecialHandlerNotInOperator(
        IEnumerable<NotInOperatorFieldDto> notInOperatorFields,
        MatchOperator matchOperator,
        DynamicParameters parameters)
    {
        var sqlBuilder = new StringBuilder();
        foreach (var notInOperatorField in notInOperatorFields)
        {
            if (notInOperatorField.Ids.Any())
            {
                var sqlOperation = SqlOperationFactory.CreateSqlOperation(matchOperator);
                var sqlResult = sqlOperation.GetSqlSentenceResult(notInOperatorField.Field, notInOperatorField.Ids, parameters, notInOperatorField.ValueType);
                sqlBuilder.Append($" {SqlConstant.LogicalOperatorAnd} {sqlResult}");
            }
            else
            {
                sqlBuilder.Append($" {SqlConstant.LogicalOperatorAnd} 1=1 ");
            }
        }

        return sqlBuilder.ToString();
    }

    private static void ValidateBuilderInputs(
        string tableName,
        List<string> queryResultFields,
        IEnumerable<InOperatorFieldDto>? inOperatorFields,
        IEnumerable<NotInOperatorFieldDto>? notInOperatorFields,
        IEnumerable<SortFieldDto>? sortFields)
    {
        if (queryResultFields == null || queryResultFields.Count == 0)
        {
            throw new ArgumentException("查询字段列表不能为空", nameof(queryResultFields));
        }

        var options = SqlBuilderConfigurer.GetCurrentOptions();
        if (!options.EnableFieldNameValidation)
        {
            return;
        }

        FieldNameValidator.ValidateFieldName(tableName, nameof(tableName));

        if (!FieldNameValidator.AreValidFieldNames(queryResultFields, out var invalidFields))
        {
            throw new ArgumentException($"查询字段包含无效字段名: {string.Join(", ", invalidFields)}", nameof(queryResultFields));
        }

        foreach (var inField in inOperatorFields ?? Enumerable.Empty<InOperatorFieldDto>())
        {
            FieldNameValidator.ValidateFieldName(inField.Field, nameof(inOperatorFields));
        }

        foreach (var notInField in notInOperatorFields ?? Enumerable.Empty<NotInOperatorFieldDto>())
        {
            FieldNameValidator.ValidateFieldName(notInField.Field, nameof(notInOperatorFields));
        }

        foreach (var sortField in sortFields ?? Enumerable.Empty<SortFieldDto>())
        {
            FieldNameValidator.ValidateFieldName(sortField.Field, nameof(sortFields));
        }
    }

    private static string GetOrderByClause(IEnumerable<SortFieldDto>? sortFields)
    {
        return string.Join(",", (sortFields ?? Enumerable.Empty<SortFieldDto>())
            .Select(p => p.Field + p.OrderStr));
    }

    private static void NotifySqlGenerated(string sql, DynamicParameters parameters)
    {
        var options = SqlBuilderConfigurer.GetCurrentOptions();
        if (options.EnableSqlLogging)
        {
            Debug.WriteLine(sql);
        }

        options.OnSqlGenerated?.Invoke(sql, parameters);
    }
}
