using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Update;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Azrng.EFCore;

/// <summary>
/// 对没有原生批量命令的提供程序使用独立的更改集，避免保存当前工作单元的其他更改。
/// </summary>
internal static class IsolatedChanges
{
    internal static Task<int> DeleteAsync<T>(DbContext context, IQueryable<T> query) where T : class
        => ApplyAsync(context, query, null);

    internal static async Task<int> ApplyAsync<T>(DbContext context, IQueryable<T> query,
        List<(string Name, Func<T, object> GetValue)> setters) where T : class
    {
        if (setters?.Count == 0) return 0;
        var rows = await query.AsNoTracking().ToListAsync().ConfigureAwait(false);
        if (rows.Count == 0) return 0;

        var adapter = context.GetService<IUpdateAdapterFactory>().CreateStandalone();
        var changes = new List<IUpdateEntry>(rows.Count);
        foreach (var row in rows)
        {
            var source = context.Entry(row);
            var values = source.Properties.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue);
            var change = adapter.CreateEntry(values, source.Metadata);
            if (setters == null)
            {
                change.EntityState = EntityState.Deleted;
            }
            else
            {
                change.EntityState = EntityState.Unchanged;
                var target = change.ToEntityEntry();
                foreach (var setter in setters)
                {
                    var property = source.Metadata.FindProperty(setter.Name);
                    if (property == null || property.IsKey())
                        throw new NotSupportedException($"内存批量更新不支持修改属性 {setter.Name}。");
                    target.Property(setter.Name).CurrentValue = setter.GetValue(row);
                    change.SetPropertyModified(property);
                }
            }

            changes.Add(change);
        }

        return await context.GetService<IDatabase>().SaveChangesAsync(changes).ConfigureAwait(false);
    }
}
