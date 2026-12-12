using System;
using System.Runtime.InteropServices;

namespace Common.Windows.Core;

/// <summary>
/// 控制键盘和鼠标输入。需要管理员权限，必须由锁定时的线程解锁。
/// </summary>
public static class BlockKeyboardMouseHelper
{
    /// <summary>
    /// 尝试锁定键盘和鼠标。权限不足或系统拒绝锁定时返回 false。
    /// </summary>
    public static bool Off()
    {
        return SetInputBlocked(true, WindowsPermissionHelper.IsAdministrator(), BlockInput);
    }

    /// <summary>
    /// 尝试恢复键盘和鼠标输入。权限不足或系统拒绝解锁时返回 false。
    /// </summary>
    public static bool On()
    {
        return SetInputBlocked(false, WindowsPermissionHelper.IsAdministrator(), BlockInput);
    }

    internal static bool SetInputBlocked(bool block, bool isAdministrator, Func<bool, bool> blockInput)
    {
        return isAdministrator && blockInput(block);
    }

    [DllImport("user32.dll")]
    private static extern bool BlockInput(bool fBlockIt);
}
