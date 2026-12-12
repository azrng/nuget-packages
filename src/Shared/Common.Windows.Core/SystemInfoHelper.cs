using Common.Windows.Core.Internal;
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Common.Windows.Core;

/// <summary>
/// 查询 Windows 操作系统、运行时间、当前会话及电源状态。
/// </summary>
public static class SystemInfoHelper
{
    /// <summary>
    /// 获取 Windows 名称、版本（含 Build 号）及操作系统架构。
    /// </summary>
    public static OperatingSystemInfo GetOsInfo()
    {
        var name = WmiHelper.ReadFirstProperty("Win32_OperatingSystem", "Caption");
        if (string.IsNullOrWhiteSpace(name))
            name = RuntimeInformation.OSDescription;

        return new OperatingSystemInfo(name.Trim(), Environment.OSVersion.Version, RuntimeInformation.OSArchitecture);
    }

    /// <summary>
    /// 根据当前 UTC 时间和系统运行时长估算启动时间，系统校时会影响估算值。
    /// </summary>
    public static DateTimeOffset GetBootTime() => DateTimeOffset.UtcNow - GetUptime();

    /// <summary>
    /// 获取系统启动以来的运行时长。
    /// </summary>
    public static TimeSpan GetUptime() => TimeSpan.FromMilliseconds(Environment.TickCount64);

    /// <summary>
    /// 检查 Windows 是否将当前会话标记为远程桌面会话。
    /// </summary>
    public static bool IsRemoteSession()
    {
        const int remoteSession = 0x1000;
        return NativeMethods.GetSystemMetrics(remoteSession) != 0;
    }

    /// <summary>
    /// 获取外部供电、充电和电量状态。系统调用失败时抛出 Win32Exception。
    /// </summary>
    public static PowerStatusInfo GetPowerStatus()
    {
        if (!NativeMethods.GetSystemPowerStatus(out var status))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        return DecodePowerStatus(status.AcLineStatus, status.BatteryFlag, status.BatteryLifePercent);
    }

    internal static PowerStatusInfo DecodePowerStatus(byte ac, byte flags, byte percent)
    {
        // 255 表示状态未知，必须先识别它再判断无电池和充电标志位。
        bool? hasBattery = flags == 255 ? null : (flags & 128) == 0;
        return new PowerStatusInfo(ac <= 1 ? ac == 1 : null, hasBattery,
            hasBattery == true ? (flags & 8) != 0 : null,
            hasBattery != false && percent <= 100 ? percent : null);
    }

    /// <summary>
    /// 获取本机系统快照。启动时间为 UTC 估算值，电源查询失败时抛出 Win32Exception。
    /// </summary>
    public static SystemSnapshot GetSystemInfo()
    {
        var os = GetOsInfo();
        var uptime = GetUptime();
        return new SystemSnapshot(os, DateTimeOffset.UtcNow - uptime, uptime, IsRemoteSession(), GetPowerStatus());
    }
}
