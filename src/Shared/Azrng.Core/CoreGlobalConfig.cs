using Azrng.Core.Enums;

namespace Azrng.Core
{
    public static class CoreGlobalConfig
    {
        /// <summary>
        /// 日志级别
        /// </summary>
        public static LogLevel MinimumLevel { get; set; } = LogLevel.Information;

        /// <summary>
        /// 是否清理本地日志
        /// </summary>
        public static bool IsClearLocalLog { get; set; } = true;

        /// <summary>
        /// 日志清理间隔（天），非正数按 7 天处理，首次启动时检查，之后在指定间隔后的凌晨 2 点检查
        /// </summary>
        public static int CleanupInterval { get; set; } = 7;

        /// <summary>
        /// 日志保留天数，按最后写入时间计算，非正数按 7 天处理
        /// </summary>
        public static int LogRetentionDays { get; set; } = 7;
    }
}
