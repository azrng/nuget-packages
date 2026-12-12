namespace Common.Windows.Core;

/// <summary>
/// Windows 识别的物理磁盘。
/// </summary>
/// <param name="Index">系统磁盘索引。</param>
/// <param name="Model">型号，未知时为空字符串。</param>
/// <param name="SerialNumber">序列号，未知时为空字符串。</param>
/// <param name="SizeBytes">容量，单位为字节，未知时为 null。</param>
public sealed record DiskInfo(
    uint Index,
    string Model,
    string SerialNumber,
    ulong? SizeBytes);
