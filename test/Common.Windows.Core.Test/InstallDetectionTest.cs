namespace Common.Windows.Core.Test;

public class InstallDetectionTest
{
    [Theory]
    [InlineData(@"C:\Apps\Editor")]
    [InlineData(@"C:\Apps\Editor\")]
    [InlineData("\"C:\\Apps\\Editor\"")]
    public void TryFindExecutable_UsesInstallLocationAsDirectory(string location)
    {
        const string expected = @"C:\Apps\Editor\bin\editor.exe";
        var found = HardwareInfo.TryFindExecutable(new[] { location }, @"bin\editor.exe", path => path == expected,
            out var installPath);

        Assert.True(found);
        Assert.Equal(expected, installPath);
    }

    [Fact]
    public void TryFindExecutable_ContinuesAfterMissingFilesAndStopsAtFirstMatch()
    {
        var locations = new[] { "", " ", "relative", @"C:\Old", @"C:\New", @"D:\Other" };
        var probes = new List<string>();

        var found = HardwareInfo.TryFindExecutable(locations, "editor.exe", path =>
        {
            probes.Add(path);
            return path == @"C:\New\editor.exe";
        }, out var installPath);

        Assert.True(found);
        Assert.Equal(@"C:\New\editor.exe", installPath);
        Assert.Equal(new[] { @"C:\Old\editor.exe", @"C:\New\editor.exe" }, probes);
    }

    [Fact]
    public void TryFindExecutable_NoExistingFile_ReturnsEmptyPath()
    {
        var found = HardwareInfo.TryFindExecutable(new[] { @"C:\Apps\Editor" }, "editor.exe", _ => false, out var path);

        Assert.False(found);
        Assert.Empty(path);
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"D:\Other\editor.exe")]
    [InlineData(@"..\editor.exe")]
    public void TryFindExecutable_RejectsPathsOutsideInstallDirectory(string executable)
    {
        var found = HardwareInfo.TryFindExecutable(new[] { @"C:\Apps\Editor" }, executable, _ => true, out var path);

        Assert.False(found);
        Assert.Empty(path);
    }

    [Fact]
    public void CheckInstall_EmptyName_DoesNotMatchAnyProduct()
    {
        Assert.False(HardwareInfo.CheckInstall(" ", "editor.exe", out var path));
        Assert.Empty(path);
    }
}
