namespace Azrng.DataAccess.Dto
{
    /// <summary>
    /// 根据schema查询表信息
    /// </summary>
    public class GetTableInfoBySchemaDto
    {
        /// <summary>
        /// 表ID
        /// </summary>
        public int TableId { get; set; }

        /// <summary>
        /// 表名
        /// </summary>
        public string TableName { get; set; } = string.Empty;

        /// <summary>
        /// 表备注
        /// </summary>
        public string TableComment { get; set; } = string.Empty;

        /// <summary>PostgreSQL 是否具备架构 USAGE 及表级 INSERT 权限。未判断时为空。</summary>
        public bool? CanInsert { get; set; }

        /// <summary>系统目录提供的非负估算行数。未知或超出范围时为空，不扫描业务表。</summary>
        public long? RowEstimate { get; set; }
    }
}
