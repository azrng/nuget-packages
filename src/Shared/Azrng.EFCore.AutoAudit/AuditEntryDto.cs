using Azrng.EFCore.AutoAudit.Config;
using Azrng.EFCore.AutoAudit.Domain;
using Azrng.EFCore.AutoAudit.Helper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Azrng.EFCore.AutoAudit;

/// <summary>
/// 审计记录
/// </summary>
public class AuditEntryDto
{
    /// <summary>
    /// 表名
    /// </summary>
    public string TableName { get; set; } = null!;

    /// <summary>
    /// 原始值
    /// </summary>
    public Dictionary<string, object?>? OriginalValues { get; set; }

    /// <summary>
    /// 新值
    /// </summary>
    public Dictionary<string, object?>? NewValues { get; set; }

    public Dictionary<string, object?> KeyValues { get; } = new();

    /// <summary>
    /// 操作类型
    /// </summary>
    public DataOperationType OperationType { get; set; }

    /// <summary>
    /// 属性
    /// </summary>
    public Dictionary<string, object?> Properties { get; } = new();

    /// <summary>
    /// 更新时间
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// 更新人
    /// </summary>
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// 是否成功
    /// </summary>
    public bool Succeeded { get; set; }

    internal AuditRecord ToAuditRecord()
    {
        return new AuditRecord
        {
            TableName = TableName,
            OperationType = OperationType,
            Extra = Properties.Count == 0 ? null : Properties.ToJson(),
            OriginValue = OriginalValues?.ToJson(),
            NewValue = NewValues?.ToJson(),
            ObjectId = KeyValues.ToJson(),
            UpdatedTime = UpdatedAt,
            Updater = UpdatedBy,
            IsSuccess = Succeeded
        };
    }
}

internal sealed class InternalAuditEntryDto : AuditEntryDto
{
    /// <summary>
    /// 临时属性
    /// </summary>
    private List<PropertyEntry>? TemporaryProperties { get; set; }

    internal InternalAuditEntryDto(EntityEntry entityEntry, AuditConfigOptions options)
    {
        TableName = entityEntry.Metadata.GetTableName() ?? entityEntry.Metadata.Name;
        OperationType = entityEntry.State switch
        {
            EntityState.Added => DataOperationType.Add,
            EntityState.Deleted => DataOperationType.Delete,
            EntityState.Modified => DataOperationType.Update,
            _ => OperationType
        };

        foreach (var property in entityEntry.Properties)
        {
            var column = property.GetColumnName();
            // CLR 属性和实际列名可能不同。所有写入路径都先执行同一过滤规则。
            if (AuditInterceptor.IsSensitiveProperty(property.Metadata.Name) ||
                AuditInterceptor.IsSensitiveProperty(column) ||
                options.PropertyFilters.Any(filter => !filter(entityEntry, property)))
                continue;

            if (property.IsTemporary)
            {
                (TemporaryProperties ??= new()).Add(property);
                continue;
            }

            Record(property, column, options.SaveUnModifiedProperties);
        }
    }

    internal void Complete(string? user, DateTimeOffset timestamp)
    {
        if (TemporaryProperties != null)
        {
            foreach (var property in TemporaryProperties)
                Record(property, property.GetColumnName(), true);
            TemporaryProperties = null;
        }

        UpdatedBy = user;
        UpdatedAt = timestamp;
        Succeeded = true;
    }

    private void Record(PropertyEntry property, string column, bool includeUnchanged)
    {
        if (property.Metadata.IsPrimaryKey())
            KeyValues[column] = JsonHelper.Snapshot(property.CurrentValue);

        if (OperationType == DataOperationType.Update && !includeUnchanged && !property.IsModified)
            return;

        if (OperationType is DataOperationType.Delete or DataOperationType.Update)
            (OriginalValues ??= new())[column] = JsonHelper.Snapshot(property.OriginalValue);
        if (OperationType is DataOperationType.Add or DataOperationType.Update)
            (NewValues ??= new())[column] = JsonHelper.Snapshot(property.CurrentValue);
    }
}
