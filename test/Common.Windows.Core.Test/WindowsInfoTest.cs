namespace Common.Windows.Core.Test;

public class WindowsInfoTest
{
    [Fact]
    public void PowerStatus_DecodesUnknownAndMissingBattery()
    {
        var unknown = SystemInfoHelper.DecodePowerStatus(255, 255, 255);
        Assert.Null(unknown.IsOnAcPower);
        Assert.Null(unknown.IsCharging);
        Assert.Null(unknown.HasBattery);
        Assert.Null(unknown.BatteryPercent);

        var none = SystemInfoHelper.DecodePowerStatus(1, 128, 0);
        Assert.True(none.IsOnAcPower);
        Assert.False(none.HasBattery);
        Assert.Null(none.BatteryPercent);

        var charging = SystemInfoHelper.DecodePowerStatus(1, 8, 42);
        Assert.True(charging.HasBattery);
        Assert.True(charging.IsCharging);
        Assert.Equal(42, charging.BatteryPercent);
    }

    [Fact]
    public void MemoryAndUptime_HaveConsistentUnits()
    {
        var memory = HardwareInfo.GetMemoryInfo();
        Assert.True(memory.TotalBytes > 0);
        Assert.True(memory.AvailableBytes <= memory.TotalBytes);
        var uptime = SystemInfoHelper.GetUptime();
        Assert.InRange(Math.Abs((uptime - TimeSpan.FromMilliseconds(Environment.TickCount64)).TotalSeconds), 0, 2);
        Assert.Equal(TimeSpan.Zero, SystemInfoHelper.GetBootTime().Offset);
    }

    [Fact]
    public void LegacyNetbios_KeptWithWarningsOnly()
    {
        var type = typeof(Win32ApiConfigHelper);
        foreach (var name in new[] { "Netbios", "Ncb", "LanaEnum", "AdapterStatus", "NameBuffer", "Astat" })
        {
            var member = Assert.Single(type.GetMember(name));
            var obsolete = Assert.Single(member.GetCustomAttributes(typeof(ObsoleteAttribute), false));
            Assert.False(Assert.IsType<ObsoleteAttribute>(obsolete).IsError);
        }
    }
}
