namespace Azrng.DataAccess.Dto
{
    /// <summary>
    /// schema表
    /// </summary>
    public class SchemaTableDto
    {
        /// <summary>
        /// schema
        /// </summary>
        public string SchemaName { get; set; } = string.Empty;

        /// <summary>
        /// 表名
        /// </summary>
        public string TableName { get; set; } = string.Empty;

        /// <summary>PostgreSQL 是否具备架构 USAGE 及表级 INSERT 权限。未判断时为空。</summary>
        public bool? CanInsert { get; set; }
    }
}
