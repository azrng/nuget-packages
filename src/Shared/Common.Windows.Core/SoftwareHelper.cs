using Azrng.Core.Helpers;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;

namespace Common.Windows.Core;

/// <summary>
/// 只读查询当前用户和本机 Windows 卸载项，未登记卸载项的软件不会出现在结果中。
/// </summary>
public static class SoftwareHelper
{
    /// <summary>
    /// 先读取当前用户，再读取本机。每个范围内优先查询 32 位视图，忽略没有显示名称的项。
    /// </summary>
    public static IReadOnlyList<InstalledSoftwareInfo> GetInstalledSoftware() => EnumerateAll().ToArray();

    /// <summary>
    /// 按显示名称子串查找软件，忽略大小写，完全匹配项优先。名称为空白时抛出 ArgumentException。
    /// </summary>
    public static IReadOnlyList<InstalledSoftwareInfo> FindInstalledSoftware(string name) => Match(EnumerateAll(), name);

    /// <summary>
    /// 判断是否有显示名称包含指定非空片段的卸载项，不检查文件是否存在。
    /// </summary>
    public static bool IsInstalled(string name)
    {
        ValidateName(name);
        return EnumerateAll().Any(item => item.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 获取首个匹配项的显示版本，优先完全匹配。未找到或未登记时返回空字符串。
    /// </summary>
    public static string GetSoftwareVersion(string name) => FindInstalledSoftware(name).FirstOrDefault()?.Version ?? string.Empty;

    /// <summary>
    /// 获取首个匹配项的安装目录，优先完全匹配。未找到或未登记时返回空字符串。
    /// </summary>
    public static string GetInstallLocation(string name) => FindInstalledSoftware(name).FirstOrDefault()?.InstallLocation ?? string.Empty;

    internal static IReadOnlyList<InstalledSoftwareInfo> Match(IEnumerable<InstalledSoftwareInfo> items, string name)
    {
        ValidateName(name);
        return items.Where(item => item.DisplayName.Contains(name, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(item => string.Equals(item.DisplayName, name, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("软件名称不能为空。", nameof(name));
    }

    private static IEnumerable<InstalledSoftwareInfo> EnumerateAll() =>
        Enumerate(RegistryHive.CurrentUser).Concat(Enumerate(RegistryHive.LocalMachine));

    internal static IEnumerable<InstalledSoftwareInfo> Enumerate(RegistryHive hive, string nameFilter = null)
    {
        const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var seen = hive == RegistryHive.CurrentUser ? new HashSet<(string KeyName, InstalledSoftwareInfo Info)>() : null;
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            if (view == RegistryView.Registry64 && !Environment.Is64BitOperatingSystem)
                yield break;

            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var entries = root.OpenSubKey(uninstall);
            if (entries == null)
                continue;

            foreach (var name in entries.GetSubKeyNames())
            {
                InstalledSoftwareInfo item;
                try
                {
                    using var entry = entries.OpenSubKey(name);
                    if (entry?.GetValue("DisplayName") is not string displayName || string.IsNullOrWhiteSpace(displayName))
                        continue;

                    if (nameFilter != null && !displayName.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
                        continue;

                    item = new InstalledSoftwareInfo(displayName,
                        entry.GetValue("DisplayVersion") as string ?? string.Empty,
                        entry.GetValue("Publisher") as string ?? string.Empty,
                        entry.GetValue("InstallLocation") as string ?? string.Empty, hive, view);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
                {
                    // 卸载项可能受权限限制或在枚举后消失，继续检查其他软件。
                    LocalLogHelper.LogError($"读取 {hive} {view} 卸载项失败，{ex.GetType().Name} (0x{ex.HResult:X8})");
                    continue;
                }

                // 两个视图可能指向同一用户项，保留键名或内容不同的独立安装。
                if (seen == null || seen.Add((name, item with { View = RegistryView.Default })))
                    yield return item;
            }
        }
    }
}
