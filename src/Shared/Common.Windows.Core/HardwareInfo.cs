using Common.Windows.Core.Internal;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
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
        return WmiHelper.ReadFirstProperty("Win32_Processor", "ProcessorId");
    }

    /// <summary>
    /// 获取索引为 0 的磁盘序列号，未获取到时返回空字符串。
    /// </summary>
    public static string GetMainDiskId()
    {
        return WmiHelper.ReadFirstProperty("Win32_DiskDrive WHERE Index = 0", "SerialNumber");
    }

    /// <summary>
    /// 获取首个具有 MAC 地址的网络适配器的地址，未获取到时返回空字符串。
    /// </summary>
    public static string GetMacAddress()
    {
        return WmiHelper.ReadFirstProperty("Win32_NetworkAdapter WHERE MACAddress IS NOT NULL", "MACAddress");
    }

    /// <summary>
    /// 获取 BIOS 序列号，未获取到时返回空字符串。
    /// </summary>
    public static string GetBiosSerial()
    {
        return WmiHelper.ReadFirstProperty("Win32_BIOS", "SerialNumber");
    }

    /// <summary>
    /// 获取首块主板的序列号，无法读取时为空字符串。
    /// </summary>
    public static string GetMotherboardSerial() => WmiHelper.ReadFirstProperty("Win32_BaseBoard", "SerialNumber");

    /// <summary>
    /// 获取系统 UUID 原始值，无法读取时为空字符串。固件可能返回全零值。
    /// </summary>
    public static string GetSystemUuid() => WmiHelper.ReadFirstProperty("Win32_ComputerSystemProduct", "UUID");

    /// <summary>
    /// 获取首个处理器的名称，无法读取时为空字符串。
    /// </summary>
    public static string GetCpuName() => WmiHelper.ReadFirstProperty("Win32_Processor", "Name");

    /// <summary>
    /// 获取系统可见的物理内存总量和可用量，单位为字节。系统调用失败时抛出 Win32Exception。
    /// </summary>
    public static MemoryInfo GetMemoryInfo()
    {
        var status = new NativeMethods.MemoryStatus { Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatus>() };
        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        return new MemoryInfo(status.TotalPhysical, status.AvailablePhysical);
    }

    /// <summary>
    /// 按磁盘索引获取物理磁盘的型号、序列号和字节容量。查询失败时返回已读取的记录。
    /// </summary>
    public static IReadOnlyList<DiskInfo> GetDiskInfos()
    {
        var disks = WmiHelper.Read("SELECT Index, Model, SerialNumber, Size FROM Win32_DiskDrive",
            row => new DiskInfo((uint)row["Index"], row["Model"]?.ToString() ?? string.Empty,
                row["SerialNumber"]?.ToString() ?? string.Empty, (ulong?)row["Size"]));
        disks.Sort((left, right) => left.Index.CompareTo(right.Index));
        return disks;
    }

    /// <summary>
    /// 采集主机名、处理器、主板、BIOS、系统 UUID、物理内存和磁盘。内存查询失败时抛出 Win32Exception。
    /// </summary>
    public static HardwareSnapshot GetHardwareInfo()
    {
        var cpu = WmiHelper.Read("SELECT Name, ProcessorId FROM Win32_Processor",
            row => (Name: row["Name"]?.ToString(), Id: row["ProcessorId"]?.ToString()),
            firstOnly: true).FirstOrDefault();
        return new HardwareSnapshot(GetHostName(), cpu.Name ?? string.Empty, cpu.Id ?? string.Empty,
            GetMotherboardSerial(), GetBiosSerial(), GetSystemUuid(), GetMemoryInfo(), GetDiskInfos());
    }

    /// <summary>
    /// 使用系统 UUID、主板序列号和 BIOS 序列号生成带 v2: 前缀的指纹。
    /// </summary>
    /// <exception cref="InvalidOperationException">未获取到有效的硬件标识。</exception>
    public static string GenerateFingerprintV2() => GenerateFingerprintV2(new FingerprintOptions());

    /// <summary>
    /// 使用硬件标识生成 V2 指纹，可选择加入网卡地址。增加或移除网卡可能改变结果。
    /// </summary>
    /// <exception cref="InvalidOperationException">未获取到有效的硬件标识。</exception>
    public static string GenerateFingerprintV2(FingerprintOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var addresses = options.IncludeMacAddress
            ? NetWorkHelper.GetNetworkAdapters()
                           .Where(adapter => adapter.Type is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                           .Select(adapter => adapter.MacAddress)
            : Array.Empty<string>();

        return FingerprintV2.FromHardware(GetSystemUuid(), GetMotherboardSerial(), GetBiosSerial(), addresses);
    }

    /// <summary>
    /// 仅使用自定义值生成带 v2: 前缀的指纹，保留字段顺序、大小写和空白，不读取本机信息。
    /// </summary>
    /// <exception cref="ArgumentException">传入空数组、全部为空白或包含 null 的数组。</exception>
    public static string GenerateFingerprintV2(params string[] values) => FingerprintV2.FromCustom(values);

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

        // 保持旧入口只检测本机范围、按原始枚举顺序匹配的约定。
        var locations = SoftwareHelper.Enumerate(RegistryHive.LocalMachine, softName)
                                      .Select(item => item.InstallLocation);
        return TryFindExecutable(locations, strExe, File.Exists, out installPath);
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
