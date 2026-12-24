namespace Azrng.DataAccess.Dto;

/// <summary>表定义。Sql 是展示用定义，IsNative 表示来自数据库原生命令，Limitations 说明重建时省略的部分。</summary>
public sealed record TableDdlDto(string Sql, bool IsNative, string? Limitations);

/// <summary>目录行数。RowCount 为空表示统计未知，Source 标明来源，IsExact 表示是否保证精确。</summary>
public sealed record TableRowEstimateDto(long? RowCount, string Source, bool IsExact);

/// <summary>数据库方言的一般能力。外键、注释修改和多语句写事务按普通表判断，限制见 Limitations，不检测权限。</summary>
public sealed record DatabaseCapabilities(bool? SupportsForeignKeys, bool? SupportsCommentEditing,
    bool? SupportsTransactions, bool? PrimaryKeyIsUnique, string Limitations);
