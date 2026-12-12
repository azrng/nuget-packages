namespace Common.Windows.Core.Test;

/// <summary>
/// 仅在显式启用时只读核对本机注册表和网卡，避免普通回归依赖运行机器的配置。
/// </summary>
internal sealed class LocalWindowsFactAttribute : FactAttribute
{
    public LocalWindowsFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("COMMON_WINDOWS_CORE_TEST_LOCAL") != "1")
            Skip = "设置 COMMON_WINDOWS_CORE_TEST_LOCAL=1 可启用本机软件与网卡核对。";
    }
}
