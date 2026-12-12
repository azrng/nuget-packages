#if NET7_0_OR_GREATER
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace Azrng.EFCore;

/// <summary>
/// 仅为不支持原生 ExecuteUpdate 的 InMemory 提供程序解释标量赋值。
/// </summary>
internal static class MemoryBatch
{
#if NET10_0_OR_GREATER
    internal static Task<int> UpdateAsync<T>(DbContext context, IQueryable<T> query,
        Action<UpdateSettersBuilder<T>> configure) where T : class
    {
        var builder = new UpdateSettersBuilder<T>();
        configure(builder);
        var setters = new List<(string, Func<T, object>)>();
        foreach (var setter in builder.BuildSettersExpression().Expressions.Cast<NewExpression>())
            setters.Add(ParseSetter<T>(setter.Arguments[0], setter.Arguments[1]));
        return IsolatedChanges.ApplyAsync(context, query, setters);
    }
#else
    internal static Task<int> UpdateAsync<T>(DbContext context, IQueryable<T> query,
        Expression<Func<SetPropertyCalls<T>, SetPropertyCalls<T>>> configure) where T : class
    {
        var setters = new List<(string, Func<T, object>)>();
        var expression = configure.Body;
        while (expression is MethodCallExpression call && call.Method.Name == nameof(SetPropertyCalls<T>.SetProperty))
        {
            setters.Add(ParseSetter<T>(call.Arguments[0], call.Arguments[1]));
            expression = call.Object;
        }

        if (expression != configure.Parameters[0])
            throw new NotSupportedException("内存批量更新仅支持连续调用 SetProperty。");

        setters.Reverse();
        return IsolatedChanges.ApplyAsync(context, query, setters);
    }
#endif

    private static (string, Func<T, object>) ParseSetter<T>(Expression property, Expression value)
    {
        if (property is not LambdaExpression selector || selector.Body is not MemberExpression member ||
            member.Expression != selector.Parameters[0])
            throw new NotSupportedException("内存批量更新仅支持直接映射的标量属性。");

        // 赋值表达式都基于修改前的同一条记录计算，保留多列更新语义。
        var lambda = value as LambdaExpression;
        var body = Expression.Convert(lambda?.Body ?? value, typeof(object));
        var parameter = lambda?.Parameters[0] ?? Expression.Parameter(typeof(T));
        return (member.Member.Name, Expression.Lambda<Func<T, object>>(body, parameter).Compile());
    }
}
#endif
