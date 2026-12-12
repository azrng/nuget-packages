using Azrng.Core.Exceptions;
using Azrng.Core.Extension;
using Azrng.Database.DynamicSqlBuilder.Model;
using Azrng.Database.DynamicSqlBuilder.SqlOperation;
using Azrng.Database.DynamicSqlBuilder.Validation;
using Dapper;
using System.Text;

namespace Azrng.Database.DynamicSqlBuilder;

public class SqlWhereClauseHelper
{
    /// <summary>
    /// 拼接where条件
    /// </summary>
    /// <param name="sqlWhereClause"></param>
    /// <param name="parameters"></param>
    /// <returns></returns>
    public static string SplicingWhereConditionSql(SqlWhereClauseInfoDto sqlWhereClause, DynamicParameters parameters)
    {
        var logicalOperator = SqlBuilderInputValidator.NormalizeLogicalOperator(sqlWhereClause.LogicalOperator);
        var predicate = BuildPredicate(sqlWhereClause, parameters, validateFields: false);
        return predicate.Length == 0 ? string.Empty : $" {logicalOperator} {predicate} ";
    }

    internal static string BuildConditions(
        IEnumerable<SqlWhereClauseInfoDto> clauses,
        DynamicParameters parameters,
        bool validateFields,
        string initialCondition = "")
    {
        var sql = new StringBuilder(initialCondition);
        foreach (var clause in clauses)
        {
            var logicalOperator = SqlBuilderInputValidator.NormalizeLogicalOperator(clause.LogicalOperator);
            var predicate = BuildPredicate(clause, parameters, validateFields);
            if (predicate.Length == 0)
            {
                continue;
            }

            // 逻辑符只连接两个有效条件，组首和空条件之后的首项没有左操作数。
            if (sql.Length > 0)
            {
                sql.Append(' ').Append(logicalOperator).Append(' ');
            }

            sql.Append(predicate);
        }

        return sql.ToString();
    }

    private static string BuildPredicate(SqlWhereClauseInfoDto clause, DynamicParameters parameters, bool validateFields)
    {
        if (clause.NestedChildrens != null)
        {
            var children = clause.NestedChildrens as ICollection<SqlWhereClauseInfoDto> ?? clause.NestedChildrens.ToList();
            if (children.Count > 0 || string.IsNullOrWhiteSpace(clause.FieldName))
            {
                var group = BuildConditions(children, parameters, validateFields);
                return group.Length == 0 ? string.Empty : $"({group})";
            }
        }

        if (validateFields)
        {
            FieldNameValidator.ValidateFieldName(clause.FieldName, nameof(clause.FieldName));
        }

        if (clause.MatchOperator == MatchOperator.And)
        {
            return GetRequiredFieldName(clause);
        }

        if (!Enum.IsDefined(clause.MatchOperator))
        {
            throw new LogicBusinessException($"不支持的操作符{clause.MatchOperator}");
        }

        if (clause.FieldValueInfos is not { Count: > 0 } fields)
        {
            return string.Empty;
        }

        var field = GetRequiredFieldName(clause);
        var operation = SqlOperationFactory.CreateSqlOperation(clause.MatchOperator);
        if (clause.MatchOperator == MatchOperator.Between)
        {
            var (begin, end) = GetTimeZoneWhereCondition(fields);
            return begin.HasValue && end.HasValue
                ? operation.GetSqlSentenceResult(field, begin.Value, end.Value, parameters).Trim()
                : string.Empty;
        }

        var values = fields.Where(x => !string.IsNullOrWhiteSpace(x.Value?.ToString()))
            .Select(x => x.Value).ToList();
        if (values.Count == 0)
        {
            values = fields.Select(x => x.Code).ToList();
        }

        if (clause.MatchOperator is MatchOperator.Like or MatchOperator.NotLike)
        {
            return operation.GetSqlSentenceResult(field, values[0]?.ToString() ?? string.Empty, parameters);
        }

        if (clause.MatchOperator is MatchOperator.In or MatchOperator.NotIn)
        {
            return operation.GetSqlSentenceResult(field, values, parameters, clause.ValueType);
        }

        if (values.Count != 1)
        {
            throw new ArgumentException("比较操作符只能指定一个值，多值匹配请使用 In 或 NotIn。", nameof(clause));
        }

        return operation.GetSqlSentenceResult(field, values[0], parameters, clause.ValueType).Trim();
    }

    private static string GetRequiredFieldName(SqlWhereClauseInfoDto sqlWhereClause)
    {
        if (string.IsNullOrWhiteSpace(sqlWhereClause.FieldName))
        {
            throw new ArgumentException("叶子查询条件必须指定字段名", nameof(sqlWhereClause));
        }

        return sqlWhereClause.FieldName;
    }

    private static (DateTime? beginTime, DateTime? endTime) GetTimeZoneWhereCondition(
        IList<FieldValueInfoDto> fieldValueInfos)
    {
        DateTime? beginTime = null;
        DateTime? endTime = null;

        if (fieldValueInfos.Count >= 1 && fieldValueInfos[0].Value != null)
        {
            var valueStr = fieldValueInfos[0].Value.ToString();
            if (!string.IsNullOrEmpty(valueStr) && valueStr.IsIntFormat())
            {
                var month = int.Parse(valueStr);
                beginTime = DateTime.Now.ToNowDateTime().AddMonths(-month).Date;
                endTime = DateTime.Now.ToNowDateTime().Date.AddDays(1);
            }
        }

        if (!beginTime.HasValue && fieldValueInfos.Count >= 2)
        {
            var value0Str = fieldValueInfos[0]?.Value?.ToString() ?? string.Empty;
            var value1Str = fieldValueInfos[1]?.Value?.ToString() ?? string.Empty;

            if (value0Str.IsDateFormat() && value1Str.IsDateFormat())
            {
                beginTime = value0Str.ToDateTime()?.Date;
                endTime = value1Str.ToDateTime()?.Date.AddDays(1);
            }
        }

        return (beginTime, endTime);
    }
}
