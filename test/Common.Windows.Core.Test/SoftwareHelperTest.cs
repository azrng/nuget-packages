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
    }
}
