namespace Common.Windows.Core.Test;

public class WindowsInfoTest
{
    [Theory]
    [InlineData(0, 1, 100, false, true, false, 100)]
    [InlineData(1, 8, 42, true, true, true, 42)]
    [InlineData(1, 9, 95, true, true, true, 95)]
    [InlineData(0, 4, 0, false, true, false, 0)]
    [InlineData(1, 128, 0, true, false, null, null)]
    [InlineData(1, 128, 100, true, false, null, null)]
    [InlineData(255, 255, 101, null, null, null, null)]
    [InlineData(255, 255, 255, null, null, null, null)]
    public void PowerStatus_HandlesCombinedFlagsAndPercentageLimits(byte ac, byte flags, byte percent,
        bool? onAc, bool? hasBattery, bool? charging, int? expectedPercent)
    {
        var status = SystemInfoHelper.DecodePowerStatus(ac, flags, percent);
        Assert.Equal(onAc, status.IsOnAcPower);
        Assert.Equal(hasBattery, status.HasBattery);
        Assert.Equal(charging, status.IsCharging);
        Assert.Equal(expectedPercent, status.BatteryPercent);
    }

    [Fact]
    public void MemoryAndUptime_HaveConsistentUnits()
    {
        var memory = HardwareInfo.GetMemoryInfo();
        Assert.True(memory.TotalBytes > 0);
        Assert.True(memory.AvailableBytes <= memory.TotalBytes);
        var uptime = SystemInfoHelper.GetUptime();
        Assert.InRange(Math.Abs((uptime - TimeSpan.FromMilliseconds(Environment.TickCount64)).TotalSeconds), 0, 2);
    }

    [Fact]
    public void BootTime_UsesUtcAndSubtractsSystemUptime()
    {
        var before = DateTimeOffset.UtcNow;
        var minUptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var boot = SystemInfoHelper.GetBootTime();
        var maxUptime = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(TimeSpan.Zero, boot.Offset);
        Assert.InRange(boot, before - maxUptime, after - minUptime);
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
