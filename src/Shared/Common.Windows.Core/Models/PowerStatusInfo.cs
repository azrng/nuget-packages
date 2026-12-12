namespace Common.Windows.Core;

/// <summary>
/// 当前电源状态，未知或不适用的值为 null。
/// </summary>
/// <param name="IsOnAcPower">是否接通外部电源。</param>
/// <param name="HasBattery">是否装有电池。</param>
/// <param name="IsCharging">是否正在充电。</param>
/// <param name="BatteryPercent">剩余电量百分比，取值 0 到 100。</param>
public sealed record PowerStatusInfo(
    bool? IsOnAcPower,
    bool? HasBattery,
    bool? IsCharging,
    int? BatteryPercent);
