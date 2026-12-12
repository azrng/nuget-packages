using Common.Windows.Core.Internal;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Common.Windows.Core.Test;

public class HardwareInfoTest
{
    [Fact]
    public void GetHostName_ReturnsCurrentHost()
    {
        var name = HardwareInfo.GetHostName();

        Assert.False(string.IsNullOrWhiteSpace(name));
        Assert.Equal(Dns.GetHostName(), name);
    }

    [WmiFact]
    public void GetCpuId_MatchesFirstProcessor()
    {
        AssertFirstValue("Win32_Processor", "ProcessorId", HardwareInfo.GetCpuId());
    }

    [WmiFact]
    public void GetMainDiskId_MatchesDiskZero()
    {
        AssertFirstValue("Win32_DiskDrive WHERE Index = 0", "SerialNumber", HardwareInfo.GetMainDiskId());
    }

    [WmiFact]
    public void GetMacAddress_MatchesFirstAdapterWithAddress()
    {
        AssertFirstValue("Win32_NetworkAdapter WHERE MACAddress IS NOT NULL", "MACAddress", HardwareInfo.GetMacAddress());
    }

    [WmiFact]
    public void GetBiosSerial_MatchesFirstBios()
    {
        AssertFirstValue("Win32_BIOS", "SerialNumber", HardwareInfo.GetBiosSerial());
    }

    [WmiFact]
    public void HardwareSnapshot_UsesTheSameFieldsAsIndividualQueries()
    {
        var snapshot = HardwareInfo.GetHardwareInfo();
        Assert.True(snapshot.HostName == Dns.GetHostName());
        AssertFirstValue("Win32_BIOS", "SerialNumber", snapshot.BiosSerial);
        AssertFirstValue("Win32_BaseBoard", "SerialNumber", snapshot.MotherboardSerial);
        AssertFirstValue("Win32_ComputerSystemProduct", "UUID", snapshot.SystemUuid);
        AssertFirstValue("Win32_Processor", "Name", snapshot.CpuName);
        AssertFirstValue("Win32_Processor", "ProcessorId", snapshot.CpuId);
        Assert.True(snapshot.Memory.TotalBytes > 0);
        Assert.True(snapshot.Disks.Select(d => d.Index).SequenceEqual(snapshot.Disks.Select(d => d.Index).OrderBy(i => i)));
        var primary = snapshot.Disks.FirstOrDefault(d => d.Index == 0);
        AssertFirstValue("Win32_DiskDrive WHERE Index = 0", "SerialNumber", primary?.SerialNumber ?? string.Empty);
    }

    [WmiFact]
    public void FingerprintV2_PublicOverloadsUseTheSelectedHardwareFields()
    {
        var uuid = HardwareInfo.GetSystemUuid();
        var board = HardwareInfo.GetMotherboardSerial();
        var bios = HardwareInfo.GetBiosSerial();
        var macs = NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(item => item.GetPhysicalAddress().ToString()).ToArray();

        Verify(Array.Empty<string>(), () => HardwareInfo.GenerateFingerprintV2());
        Verify(Array.Empty<string>(), () => HardwareInfo.GenerateFingerprintV2(new FingerprintOptions()));
        Verify(macs, () => HardwareInfo.GenerateFingerprintV2(new FingerprintOptions { IncludeMacAddress = true }));

        void Verify(string[] addresses, Func<string> generate)
        {
            string expected;
            try
            {
                expected = FingerprintV2.FromHardware(uuid, board, bios, addresses);
            }
            catch (InvalidOperationException)
            {
                // 虚拟机可能没有有效的固件标识，公开入口也必须拒绝签发固定指纹。
                Assert.Throws<InvalidOperationException>(() => generate());
                return;
            }

            Assert.True(string.Equals(expected, generate(), StringComparison.Ordinal));
        }
    }

    [WmiFact]
    public void Disks_MatchPhysicalDiskIndexesModelsAndByteSizes()
    {
        using var searcher = new ManagementObjectSearcher("SELECT Index, Model, Size FROM Win32_DiskDrive");
        using var items = searcher.Get();
        var expected = new SortedDictionary<uint, (string Model, ulong? Size)>();
        foreach (ManagementBaseObject item in items)
        {
            using (item)
            {
                var index = Convert.ToUInt32(item["Index"]);
                var size = item["Size"];
                expected.Add(index, (item["Model"]?.ToString() ?? string.Empty, size == null ? null : Convert.ToUInt64(size)));
            }
        }

        var actual = HardwareInfo.GetDiskInfos();
        Assert.Equal(expected.Keys, actual.Select(d => d.Index));
        foreach (var disk in actual)
        {
            Assert.Equal(expected[disk.Index].Size, disk.SizeBytes);
            Assert.True(string.Equals(expected[disk.Index].Model, disk.Model, StringComparison.Ordinal));
        }
    }

    [WmiFact]
    public void SystemSnapshot_ReportsRuntimeAndWindowsState()
    {
        var before = DateTimeOffset.UtcNow;
        var snapshot = SystemInfoHelper.GetSystemInfo();
        Assert.InRange(snapshot.BootTime + snapshot.Uptime, before, DateTimeOffset.UtcNow);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.OperatingSystem.Name));
        Assert.Equal(Environment.OSVersion.Version, snapshot.OperatingSystem.Version);
        Assert.Equal(RuntimeInformation.OSArchitecture, snapshot.OperatingSystem.Architecture);
        Assert.Equal(TimeSpan.Zero, snapshot.BootTime.Offset);
        Assert.Equal(SystemInfoHelper.IsRemoteSession(), snapshot.IsRemoteSession);
        Assert.NotNull(snapshot.PowerStatus);
    }

    [WmiFact]
    public void GenerateFingerprint_UsesOriginalHardwareOrder()
    {
        var expected = HardwareInfo.GenerateFingerprint(HardwareInfo.GetCpuId(), HardwareInfo.GetBiosSerial(),
            HardwareInfo.GetMainDiskId(), HardwareInfo.GetMacAddress());

        Assert.Equal(expected, HardwareInfo.GenerateFingerprint());
    }

    [Theory]
    [InlineData("设备A", "123", "e7217ec5f2b517f7c3dfaab64d6e73ed3d1e7fad00e7cf0b2b144385828b5986")]
    [InlineData("ab", "c", "91ba740448cbb7e3662600aeb2832f2c99effed967f396d400239583344056a0")]
    [InlineData("", "", "99ec5089644067f52de04703f4de0e9cbf99e21ceea0229bf79bd2f877185dd4")]
    public void GenerateFingerprint_MatchesVersion006(string first, string second, string expected)
    {
        Assert.Equal(expected, HardwareInfo.GenerateFingerprint(first, second));
    }

    [Fact]
    public void GenerateFingerprint_RejectsNullArray()
    {
        Assert.Throws<ArgumentNullException>(() => HardwareInfo.GenerateFingerprint(null));
    }

    private static void AssertFirstValue(string source, string property, string actual)
    {
        using var searcher = new ManagementObjectSearcher($"SELECT {property} FROM {source}");
        using var items = searcher.Get();
        using var rows = items.GetEnumerator();
        using var first = rows.MoveNext() ? rows.Current : null;
        var expected = first?[property]?.ToString() ?? string.Empty;

        // 不在断言失败时输出硬件标识。
        Assert.True(string.Equals(expected, actual, StringComparison.Ordinal));
    }

    private sealed class WmiFactAttribute : FactAttribute
    {
        public WmiFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("COMMON_WINDOWS_CORE_TEST_WMI") != "1")
                Skip = "默认跳过本机硬件查询。将 COMMON_WINDOWS_CORE_TEST_WMI 设为 1 可启用。";
        }
    }
}
