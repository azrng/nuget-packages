using Azrng.Core.Model;

namespace Azrng.EFCore
{
    /// <summary>
    /// EFCore公共配置
    /// </summary>
    public static class EfCoreGlobalConfig
    {
        /// <summary>
        /// 最后注册的数据库类型，仅供兼容旧代码。多上下文场景使用各自的模型配置。
        /// </summary>
        public static DatabaseType DbType { get; internal set; }

        // 手动设置的默认映射仅用于未使用提供程序扩展注册的上下文。
        internal static ModelOptions Defaults { get; private set; } = new(default, false, null, null);

        /// <summary>
        /// 老的创建人
        /// </summary>
        internal const string OldCreator = "creater";

        /// <summary>
        /// 老的更新人
        /// </summary>
        internal const string OldUpdater = "modifyer";

        /// <summary>
        /// 老的更新时间
        /// </summary>
        internal const string OldUpdateTime = "modify_time";

        /// <summary>
        /// 设置配置
        /// </summary>
        /// <param name="databaseType"></param>
        /// <param name="schema"></param>
        /// <param name="useOldUpdateColumn"></param>
        public static void SetConfig(DatabaseType databaseType, bool useOldUpdateColumn, string schema = "")
        {
            DbType = databaseType;
            Defaults = new ModelOptions(databaseType, useOldUpdateColumn,
                databaseType == DatabaseType.PostgresSql ? schema : null, null);
        }
    }
}