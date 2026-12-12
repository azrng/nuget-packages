using Azrng.Core.Helpers;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace Common.Windows.Core;

/// <summary>
/// 读取 Windows 硬件信息、生成设备指纹并检测本机软件安装情况。
/// </summary>
public class HardwareInfo
{
    /// <summary>
    /// 获取本机的 DNS 主机名。
    /// </summary>
    public static string GetHostName()
    {
        return System.Net.Dns.GetHostName();
    }

    /// <summary>
    /// 获取首个处理器的编号，未获取到时返回空字符串。
    /// </summary>
    public static string GetCpuId()
    {
        return ReadFirstProperty("Win32_Processor", "ProcessorId");
    }

    /// <summary>
    /// 获取索引为 0 的磁盘序列号，未获取到时返回空字符串。
    /// </summary>
    public static string GetMainDiskId()
    {
        return ReadFirstProperty("Win32_DiskDrive WHERE Index = 0", "SerialNumber");
    }

    /// <summary>
    /// 获取首个具有 MAC 地址的网络适配器的地址，未获取到时返回空字符串。
    /// </summary>
    public static string GetMacAddress()
    {
        return ReadFirstProperty("Win32_NetworkAdapter WHERE MACAddress IS NOT NULL", "MACAddress");
    }

    /// <summary>
    /// 获取 BIOS 序列号，未获取到时返回空字符串。
    /// </summary>
    public static string GetBiosSerial()
    {
        return ReadFirstProperty("Win32_BIOS", "SerialNumber");
    }

    private static string ReadFirstProperty(string source, string property)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher($"SELECT {property} FROM {source}");
            using var items = searcher.Get();
            using var rows = items.GetEnumerator();
            if (!rows.MoveNext())
                return string.Empty;

            using var first = rows.Current;
            return first[property]?.ToString() ?? string.Empty;
        }
        catch (Exception ex)
        {
            // 兼容已有指纹中缺失的硬件字段，日志不包含设备标识。
            LocalLogHelper.LogError($"读取 WMI {source}.{property} 失败，{ex.GetType().Name} (0x{ex.HResult:X8})");
            return string.Empty;
        }
    }

    /// <summary>
    /// 生成 64 位小写十六进制 SHA-256 指纹。
    /// </summary>
    /// <param name="values">按顺序直接拼接的自定义值。省略时依次使用 CPU、BIOS、磁盘和 MAC 信息。</param>
    public static string GenerateFingerprint(params string[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        // 既有授权依赖字段顺序、原始空白和无分隔符的拼接方式。
        var data = values.Length == 0
            ? string.Concat(GetCpuId(), GetBiosSerial(), GetMainDiskId(), GetMacAddress())
            : string.Concat(values);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(data + WindowsConfigConst.Salt));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// 检查本机卸载项中是否有名称匹配且安装目录下存在指定文件的软件。
    /// </summary>
    /// <param name="softName">软件显示名称的非空片段，忽略大小写。</param>
    /// <param name="strExe">相对于安装目录的可执行文件路径。</param>
    /// <param name="installPath">成功时为完整文件路径，未找到时为空字符串。</param>
    /// <returns>找到匹配的软件和文件时返回 true。</returns>
    public static bool CheckInstall(string softName, string strExe, out string installPath)
    {
        if (string.IsNullOrWhiteSpace(softName))
        {
            installPath = string.Empty;
            return false;
        }

        return TryFindExecutable(GetInstallLocations(softName), strExe, File.Exists, out installPath);
    }

    private static IEnumerable<string> GetInstallLocations(string softName)
    {
        const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        // 显式选择视图，避免 32 位进程重复读取同一组卸载项。
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            if (view == RegistryView.Registry64 && !Environment.Is64BitOperatingSystem)
                yield break;

            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var entries = machine.OpenSubKey(uninstall);
            if (entries == null)
                continue;

            foreach (var name in entries.GetSubKeyNames())
            {
                string location;
                try
                {
                    using var entry = entries.OpenSubKey(name);
                    if (entry?.GetValue("DisplayName") is not string displayName ||
                        !displayName.Contains(softName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    location = entry.GetValue("InstallLocation") as string;
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
                {
                    // 卸载项可能受权限限制或在枚举后消失，继续检查其他软件。
                    LocalLogHelper.LogError($"读取 {view} 卸载项失败，{ex.GetType().Name} (0x{ex.HResult:X8})");
                    continue;
                }

                if (location != null)
                    yield return location;
            }
        }
    }

    internal static bool TryFindExecutable(IEnumerable<string> locations, string strExe,
        Func<string, bool> fileExists, out string installPath)
    {
        installPath = string.Empty;
        if (string.IsNullOrWhiteSpace(strExe) || Path.IsPathRooted(strExe) ||
            Array.IndexOf(strExe.Split('\\', '/'), "..") >= 0)
            return false;

        foreach (var location in locations)
        {
            var directory = location.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory))
                continue;

            var candidate = Path.Combine(directory, strExe);
            if (!fileExists(candidate))
                continue;

            installPath = candidate;
            return true;
        }

        return false;
    }
}
