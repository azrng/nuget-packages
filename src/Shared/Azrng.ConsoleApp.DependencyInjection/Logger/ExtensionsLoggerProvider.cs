using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Azrng.ConsoleApp.DependencyInjection.Logger
{
    public class ExtensionsLoggerProvider : ILoggerProvider
    {
        /// <summary>
        /// 配置中 Logging:LogLevel 的默认级别键
        /// </summary>
        private const string DefaultLevelKey = "Logging:LogLevel:Default";

        /// <summary>
        /// 配置中 Logging:LogLevel 的类别前缀，如 Logging:LogLevel:Microsoft
        /// </summary>
        private const string LevelSectionKey = "Logging:LogLevel";

        private readonly IConfiguration? _configuration;

        /// <summary>
        /// 创建提供程序。传 null 配置时仅按 <see cref="Core.CoreGlobalConfig.MinimumLevel"/> 判级（旧行为）。
        /// </summary>
        /// <param name="configuration">应用配置，用于读取 Logging:LogLevel 节；可为 null。</param>
        public ExtensionsLoggerProvider(IConfiguration? configuration = null)
        {
            _configuration = configuration;
        }

        public ILogger CreateLogger(string categoryName)
        {
            return new ExtensionsLogger(categoryName, ResolveMinimumLevel(categoryName));
        }

        /// <summary>
        /// 按 MEL 语义从 Logging:LogLevel 节解析该类别的最低日志级别：
        /// 先精确匹配类别，再逐级回退类别前缀（如 A:B:C → A:B → A），最后取 Default；均未配置返回 null。
        /// </summary>
        private LogLevel? ResolveMinimumLevel(string categoryName)
        {
            if (_configuration is null)
            {
                return null;
            }

            var level = ParseLevel(_configuration[$"{LevelSectionKey}:{categoryName}"]);
            if (level is not null)
            {
                return level;
            }

            // 逐级截断类别前缀做最长前缀匹配（与 MEL LoggerFilter 行为对齐：类别段按 . 或 : 分隔）
            var prefix = categoryName;
            while (true)
            {
                var index = prefix.LastIndexOfAny([':', '.']);
                if (index <= 0)
                {
                    break;
                }

                prefix = prefix[..index];
                level = ParseLevel(_configuration[$"{LevelSectionKey}:{prefix}"]);
                if (level is not null)
                {
                    return level;
                }
            }

            return ParseLevel(_configuration[DefaultLevelKey]);
        }

        private static LogLevel? ParseLevel(string? value)
        {
            return Enum.TryParse<LogLevel>(value, ignoreCase: true, out var level) && level != LogLevel.None
                ? level
                : null;
        }

        public void Dispose() { }
    }
}
