using System.Drawing;
using System.Runtime.InteropServices;

namespace Common.Windows.Core.Test;

public class WindowEnumeratorTest
{
    [Theory]
    [InlineData(-1920, -50, true)]
    [InlineData(-1, 1029, true)]
    [InlineData(-1921, 500, false)]
    [InlineData(0, 500, false)]
    [InlineData(-900, -51, false)]
    [InlineData(-900, 1030, false)]
    public void CheckMousePosition_IncludesEdgesOnSecondaryMonitor(int x, int y, bool expected)
    {
        Assert.Equal(expected, WindowEnumerator.CheckMousePosition(x, y, -1920, -1, -50, 1029));
    }

    [Theory]
    [InlineData(-32000, -32000, true)]
    [InlineData(-32000, 0, false)]
    public void WindowInfo_ManualSnapshotPreservesCoordinateConvention(int left, int top, bool minimized)
    {
        var window = new WindowEnumerator.WindowInfo(IntPtr.Zero, "测试类", "标题", true, new Rectangle(left, top, 1, 1));

        Assert.Equal(minimized, window.IsMinimized);
    }

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 0)]
    [InlineData(true, false, -32000)]
    [InlineData(true, true, 0)]
    public void FindAll_PreservesLongUnicodeTitlesAndVisibility(bool visible, bool minimized, int position)
    {
        var prefix = $"Case测试🪟{Guid.NewGuid():N}" + new string('字', 600);
        var title = prefix + " - 结尾";

        // 无焦点、无任务栏按钮的零尺寸窗口，不干扰用户桌面。
        const uint toolWindowNoActivate = 0x08000080;
        const uint popup = 0x80000000;
        const uint visibleStyle = 0x10000000;
        const uint minimizedStyle = 0x20000000;
        var style = popup | (visible ? visibleStyle : 0) | (minimized ? minimizedStyle : 0);
        var handle = CreateWindowEx(toolWindowNoActivate, "STATIC", $"  {title}  ", style,
            position, position, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero, handle);
        try
        {
            var window = Assert.Single(WindowEnumerator.FindAll(w => w.Hwnd == handle));
            Assert.Equal(title, window.Title);
            Assert.Equal(visible, window.IsVisible);
            Assert.Equal(minimized, window.IsMinimized);
            Assert.Equal(visible && !minimized, WindowEnumerator.FindAll().Any(w => w.Hwnd == handle));
            Assert.Equal(visible, WindowEnumerator.ExistWindowsForTitle(prefix));
            Assert.False(WindowEnumerator.ExistWindowsForTitle(prefix.ToLowerInvariant()));
            Assert.False(WindowEnumerator.ExistWindowsForTitle(title + "其他"));
        }
        finally
        {
            DestroyWindow(handle);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr handle);
}
