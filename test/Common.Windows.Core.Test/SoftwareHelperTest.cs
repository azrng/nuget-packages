using Microsoft.Win32;

namespace Common.Windows.Core.Test;

public class SoftwareHelperTest
{
    [Fact]
    public void Search_PrefersExactNameAndKeepsDistinctScopes()
    {
        var tools = new InstalledSoftwareInfo("Editor Tools", "2", "", "", RegistryHive.LocalMachine, RegistryView.Registry32);
        var machine = new InstalledSoftwareInfo("Editor", "1", "", @"C:\Apps", RegistryHive.LocalMachine, RegistryView.Registry64);
        var user = new InstalledSoftwareInfo("Editor", "1", "", @"C:\Apps", RegistryHive.CurrentUser, RegistryView.Registry32);
        var other = new InstalledSoftwareInfo("Other", "", "", "", RegistryHive.CurrentUser, RegistryView.Registry32);

        var result = SoftwareHelper.Match(new[] { tools, machine, user, other }, "editor");
        Assert.Equal(new[] { machine, user, tools }, result);
    }

    [Fact]
    public void Search_EmptyNameCannotMatchEverything()
    {
        Assert.Throws<ArgumentException>(() => SoftwareHelper.FindInstalledSoftware(" "));
        Assert.Throws<ArgumentException>(() => SoftwareHelper.IsInstalled(""));
        Assert.Throws<ArgumentException>(() => SoftwareHelper.GetSoftwareVersion("\t"));
        Assert.Throws<ArgumentException>(() => SoftwareHelper.GetInstallLocation("\r\n"));
    }

    [LocalWindowsFact]
    public void PublicQueries_MissingProductHasNoVersionLocationOrExecutable()
    {
        var missing = Guid.NewGuid().ToString("N");
        Assert.Empty(SoftwareHelper.FindInstalledSoftware(missing));
        Assert.False(SoftwareHelper.IsInstalled(missing));
        Assert.Empty(SoftwareHelper.GetSoftwareVersion(missing));
        Assert.Empty(SoftwareHelper.GetInstallLocation(missing));
        Assert.False(HardwareInfo.CheckInstall(missing, "test.exe", out var path));
        Assert.Empty(path);
    }

    [LocalWindowsFact]
    public void InstalledSoftware_MatchesRegisteredMetadataInBothScopes()
    {
        var all = SoftwareHelper.GetInstalledSoftware();
        Assert.NotEmpty(all);
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
            var expected = new HashSet<InstalledSoftwareInfo>();
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                if (view == RegistryView.Registry64 && !Environment.Is64BitOperatingSystem)
                    continue;

                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var entries = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (entries == null)
                    continue;

                foreach (var keyName in entries.GetSubKeyNames())
                {
                    using var key = entries.OpenSubKey(keyName);
                    if (key?.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name))
                        continue;

                    var entry = new InstalledSoftwareInfo(name,
                        key.GetValue("DisplayVersion") as string ?? string.Empty,
                        key.GetValue("Publisher") as string ?? string.Empty,
                        key.GetValue("InstallLocation") as string ?? string.Empty, hive, view);
                    expected.Add(ForComparison(entry));
                }
            }

            // 不在测试报告里展开本机完整的软件清单。
            Assert.True(expected.SetEquals(all.Where(item => item.Hive == hive).Select(ForComparison)));
        }

        // 两个视图可能共享用户卸载项，查询只保留首次读取的视图。本机卸载项按视图独立核对。
        static InstalledSoftwareInfo ForComparison(InstalledSoftwareInfo item) =>
            item.Hive == RegistryHive.CurrentUser ? item with { View = RegistryView.Default } : item;
    }

    [LocalWindowsFact]
    public void PublicQueries_ReturnMetadataOfFirstExactMatch()
    {
        var installed = SoftwareHelper.GetInstalledSoftware();
        var sample = installed.DistinctBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                              .OrderByDescending(item => item.InstallLocation.Length > 0)
                              .ThenByDescending(item => item.Version.Length > 0)
                              .First();
        var query = sample.DisplayName.ToUpperInvariant();
        Assert.True(SoftwareHelper.IsInstalled(query));
        Assert.True(sample == SoftwareHelper.FindInstalledSoftware(query).FirstOrDefault());
        Assert.True(sample.Version == SoftwareHelper.GetSoftwareVersion(query));
        Assert.True(sample.InstallLocation == SoftwareHelper.GetInstallLocation(query));
    }
}
