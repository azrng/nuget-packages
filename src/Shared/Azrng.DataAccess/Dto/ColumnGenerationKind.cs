namespace Azrng.DataAccess.Dto;

/// <summary>列值的默认生成方式，不代表是否允许显式写入。</summary>
public enum ColumnGenerationKind
{
    /// <summary>当前提供方未识别。</summary>
    Unknown,
    /// <summary>普通列。</summary>
    None,
    /// <summary>有默认值。</summary>
    Default,
    /// <summary>自增列。</summary>
    AutoIncrement,
    /// <summary>序列默认值。</summary>
    Sequence,
    /// <summary>总是生成的标识列。</summary>
    IdentityAlways,
    /// <summary>允许赋值的标识列。</summary>
    IdentityByDefault,
    /// <summary>存储计算列。</summary>
    Stored,
    /// <summary>虚拟计算列。</summary>
    Virtual,
    /// <summary>物化列。</summary>
    Materialized,
    /// <summary>别名列。</summary>
    Alias,
    /// <summary>仅写入时使用的临时列。</summary>
    Ephemeral
}
