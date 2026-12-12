namespace Common.Windows.Core;

/// <summary>
/// 使用本机硬件生成 V2 设备指纹的选项。
/// </summary>
public sealed class FingerprintOptions
{
    /// <summary>
    /// 是否加入网卡 MAC 地址，默认关闭。启用后增删网卡可能导致指纹变化。
    /// </summary>
    public bool IncludeMacAddress { get; init; }
}
