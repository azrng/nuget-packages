using System;

namespace Common.Windows.Core;

/// <summary>
/// 当前 Windows 系统状态。
/// </summary>
/// <param name="OperatingSystem">系统版本和架构。</param>
/// <param name="BootTime">用当前 UTC 时间减去运行时长估算的启动时间。</param>
/// <param name="Uptime">启动以来的时长。</param>
/// <param name="IsRemoteSession">当前会话是否为远程桌面会话。</param>
/// <param name="PowerStatus">电源和电池状态。</param>
public sealed record SystemSnapshot(
    OperatingSystemInfo OperatingSystem,
    DateTimeOffset BootTime,
    TimeSpan Uptime,
    bool IsRemoteSession,
    PowerStatusInfo PowerStatus);
