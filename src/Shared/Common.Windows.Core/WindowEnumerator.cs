using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Common.Windows.Core;

/// <summary>
/// 查询 Windows 顶层窗口及鼠标坐标。
/// </summary>
public class WindowEnumerator
{
    /// <summary>
    /// 检查鼠标坐标是否在指定范围内（含边界）。
    /// </summary>
    /// <param name="mouseX">当前x坐标</param>
    /// <param name="mouseY">当前y坐标</param>
    /// <param name="rangeXStart">开始x坐标</param>
    /// <param name="rangeXEnd">结束x坐标</param>
    /// <param name="rangeYStart">开始y坐标</param>
    /// <param name="rangeYEnd">结束y坐标</param>
    public static bool CheckMousePosition(int mouseX, int mouseY, int rangeXStart, int rangeXEnd, int rangeYStart, int rangeYEnd)
    {
        return mouseX >= rangeXStart && mouseX <= rangeXEnd &&
               mouseY >= rangeYStart && mouseY <= rangeYEnd;
    }

    /// <summary>
    /// 检查是否有可见窗口的非空标题以指定前缀开头，包含已最小化的窗口。
    /// </summary>
    /// <param name="title">区分大小写的标题前缀。</param>
    public static bool ExistWindowsForTitle(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var found = false;
        EnumWindows((handle, _) =>
        {
            if (GetParent(handle) != IntPtr.Zero || !IsWindowVisible(handle))
                return true;

            var text = ReadTitle(handle);
            found = text.Length > 0 && text.StartsWith(title, StringComparison.CurrentCulture);
            return !found;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// 枚举无父窗口或所有者的顶层窗口。默认仅返回可见、未最小化且标题非空的窗口。
    /// </summary>
    /// <param name="match">自定义条件替代默认筛选，可匹配隐藏窗口。</param>
    /// <returns>符合条件的窗口信息。</returns>
    public static IReadOnlyList<WindowInfo> FindAll(Predicate<WindowInfo> match = null)
    {
        var windows = new List<WindowInfo>();
        var className = new StringBuilder(256);
        EnumWindows((handle, _) =>
        {
            if (GetParent(handle) != IntPtr.Zero)
                return true;

            var visible = IsWindowVisible(handle);
            if (match == null && !visible)
                return true;

            var minimized = IsIconic(handle);
            if (match == null && minimized)
                return true;

            var title = ReadTitle(handle);
            if (match == null && title.Length == 0)
                return true;

            GetWindowRect(handle, out var rect);
            var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            className.Clear();
            GetClassName(handle, className, className.Capacity);
            windows.Add(new WindowInfo(handle, className.ToString(), title, visible, bounds, minimized));

            return true;
        }, IntPtr.Zero);

        // 在托管代码中执行调用方的筛选条件，避免其异常跨越 Win32 回调边界。
        return match == null ? windows : windows.FindAll(match);
    }

    private static string ReadTitle(IntPtr handle)
    {
        var length = GetWindowTextLength(handle);
        if (length <= 0)
            return string.Empty;

        var buffer = new StringBuilder(length + 1);
        GetWindowText(handle, buffer, buffer.Capacity);
        return buffer.ToString().Trim();
    }

    private delegate bool WndEnumProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WndEnumProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lptrString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out LPRECT rect);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct LPRECT
    {
        public readonly int Left;
        public readonly int Top;
        public readonly int Right;
        public readonly int Bottom;
    }

    /// <summary>
    /// 获取 Win32 窗口的一些基本信息。
    /// </summary>
    public readonly struct WindowInfo
    {
        /// <summary>
        /// 根据窗口信息创建快照。手动构造时沿用左上角坐标 (-32000, -32000) 表示最小化的约定。
        /// </summary>
        public WindowInfo(IntPtr hWnd, string className, string title, bool isVisible, Rectangle bounds)
            : this(hWnd, className, title, isVisible, bounds, bounds.Left == -32000 && bounds.Top == -32000)
        {
        }

        internal WindowInfo(IntPtr hWnd, string className, string title, bool isVisible, Rectangle bounds, bool isMinimized)
        {
            Hwnd = hWnd;
            ClassName = className;
            Title = title;
            IsVisible = isVisible;
            Bounds = bounds;
            IsMinimized = isMinimized;
        }

        /// <summary>
        /// 获取窗口句柄。
        /// </summary>
        public IntPtr Hwnd { get; }

        /// <summary>
        /// 获取窗口类名。
        /// </summary>
        public string ClassName { get; }

        /// <summary>
        /// 获取窗口标题。
        /// </summary>
        public string Title { get; }

        /// <summary>
        /// 获取窗口当前是否可见。
        /// </summary>
        public bool IsVisible { get; }

        /// <summary>
        /// 获取窗口当前的位置和尺寸。
        /// </summary>
        private Rectangle Bounds { get; }

        /// <summary>
        /// 获取窗口当前是否是最小化的。
        /// </summary>
        public bool IsMinimized { get; }
    }
}
