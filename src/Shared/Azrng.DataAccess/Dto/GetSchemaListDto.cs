namespace Azrng.DataAccess.Dto
{
    /// <summary>
    /// 获取数据库Schema列表
    /// </summary>
    public class GetSchemaListDto
    {
        /// <summary>
        /// schema名称
        /// </summary>
        public string SchemaName { get; set; } = string.Empty;

        /// <summary>
        /// schema说明
        /// </summary>
        public string SchemaComment { get; set; } = string.Empty;

        /// <summary>架构所有者，未提供时为空字符串。</summary>
        public string SchemaOwner { get; set; } = string.Empty;
    }
}
