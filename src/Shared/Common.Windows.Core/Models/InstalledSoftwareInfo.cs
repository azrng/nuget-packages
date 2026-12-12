using Microsoft.Win32;

namespace Common.Windows.Core;

/// <summary>
/// 来自 Windows 卸载项的软件信息，缺失的文本字段为空字符串。
/// </summary>
/// <param name="DisplayName">软件显示名称。</param>
/// <param name="Version">发布方提供的显示版本。</param>
/// <param name="Publisher">发布方名称。</param>
/// <param name="InstallLocation">登记的安装目录，未验证目录存在性。</param>
/// <param name="Hive">当前用户或本机注册表范围。</param>
/// <param name="View">读取此项所用的注册表视图，不代表应用位数。</param>
public sealed record InstalledSoftwareInfo(
    string DisplayName,
    string Version,
    string Publisher,
    string InstallLocation,
    RegistryHive Hive,
    RegistryView View);
