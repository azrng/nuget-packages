namespace Azrng.DataAccess.Dto
{
    /// <summary>
    /// 查询表下列信息
    /// </summary>
    public class ColumnInfoDto
    {
        /// <summary>
        /// 表名
        /// </summary>
        public string TableName { get; set; } = string.Empty;

        /// <summary>
        /// 列名
        /// </summary>
        public string ColumnName { get; set; } = string.Empty;

        /// <summary>
        /// 列类型
        /// </summary>
        public string ColumnType { get; set; } = string.Empty;

        /// <summary>
        /// 列长度
        /// </summary>
        public string ColumnLength { get; set; } = string.Empty;

        /// <summary>
        /// 列默认值
        /// </summary>
        public string ColumnDefault { get; set; } = string.Empty;

        /// <summary>
        /// 是否为标识列
        /// </summary>
        public bool IsIdentity { get; set; }

        /// <summary>列值生成方式。未提供元数据时为 Unknown。</summary>
        public ColumnGenerationKind GenerationKind { get; set; }

        /// <summary>数据库报告的生成表达式或默认值，可能为空，不能直接作为可执行脚本。</summary>
        public string? GenerationExpression { get; set; }

        /// <summary>普通 INSERT 能否显式指定值，未知时为空，不含覆盖系统值等特例。</summary>
        public bool? IsInsertable { get; set; }

        /// <summary>普通更新能否显式赋值，未知时为空，不代表当前用户权限。</summary>
        public bool? IsUpdatable { get; set; }

        /// <summary>所在主键整体是否保证唯一，非主键或未知时为空，不表示组合键的单列唯一。</summary>
        public bool? IsPrimaryKeyUnique { get; set; }

        /// <summary>
        /// 列备注
        /// </summary>
        public string? ColumnComment { get; set; }

        /// <summary>
        /// 是否为null
        /// </summary>
        public bool IsNull { get; set; }

        /// <summary>
        /// 是否为主键列
        /// </summary>
        public bool IsPrimaryKey { get; set; }

        /// <summary>
        /// 是否是外键
        /// </summary>
        public bool IsForeignKey { get; set; }

        /// <summary>
        /// 排序值
        /// </summary>
        public int RowNumber { get; set; }

        /// <summary>数据库原生类型，含数据库提供的长度、精度、修饰符等。</summary>
        public string NativeType { get; set; } = string.Empty;

        /// <summary>是否有覆盖所有行的单列唯一键或主键，空值语义仍取决于数据库。未判断时为空。</summary>
        public bool? IsUnique { get; set; }

        /// <summary>MySQL 原始附加属性。</summary>
        public string? Extra { get; set; }

        /// <summary>MySQL 列字符集名称。</summary>
        public string? CharacterSetName { get; set; }

        /// <summary>MySQL 列排序规则。</summary>
        public string? CollationName { get; set; }

        /// <summary>MySQL COLUMN_DEFAULT 原始值，数据库返回空时保留空。</summary>
        public string? RawDefault { get; set; }

        /// <summary>MySQL GENERATION_EXPRESSION 原始值，不混入普通默认值。</summary>
        public string? ComputedExpression { get; set; }
    }
}
