namespace Common.Windows.Core;

/// <summary>
/// 采集时操作系统可见的物理内存容量。
/// </summary>
/// <param name="TotalBytes">物理内存总字节数。</param>
/// <param name="AvailableBytes">可用物理内存字节数。</param>
public sealed record MemoryInfo(
    ulong TotalBytes,
    ulong AvailableBytes);
