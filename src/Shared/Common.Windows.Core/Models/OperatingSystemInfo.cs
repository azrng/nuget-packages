using System;
using System.Runtime.InteropServices;

namespace Common.Windows.Core;

/// <summary>
/// Windows 操作系统版本和体系结构。
/// </summary>
/// <param name="Name">系统名称，WMI 不可用时使用运行时描述。</param>
/// <param name="Version">包含 Build 号的系统版本。</param>
/// <param name="Architecture">操作系统架构，与当前进程位数无关。</param>
public sealed record OperatingSystemInfo(
    string Name,
    Version Version,
    Architecture Architecture);
