using System.Collections.Generic;

namespace Common.Windows.Core;

/// <summary>
/// 一次采集的硬件信息，标识字段不可用时为空字符串。
/// </summary>
/// <param name="HostName">DNS 主机名。</param>
/// <param name="CpuName">首个处理器的名称。</param>
/// <param name="CpuId">首个处理器的编号。</param>
/// <param name="MotherboardSerial">主板序列号。</param>
/// <param name="BiosSerial">BIOS 序列号。</param>
/// <param name="SystemUuid">系统 UUID 原始值，可能为厂商占位值。</param>
/// <param name="Memory">物理内存信息。</param>
/// <param name="Disks">按索引排列的物理磁盘。</param>
public sealed record HardwareSnapshot(
    string HostName,
    string CpuName,
    string CpuId,
    string MotherboardSerial,
    string BiosSerial,
    string SystemUuid,
    MemoryInfo Memory,
    IReadOnlyList<DiskInfo> Disks);
