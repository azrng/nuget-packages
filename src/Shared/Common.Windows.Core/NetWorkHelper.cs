using System;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Common.Windows.Core;

/// <summary>
/// 网络检测
/// </summary>
public static class NetWorkHelper
{
    /// <summary>
    /// 向 www.baidu.com 发送 Ping，收到成功应答时返回 true。
    /// </summary>
    public static bool PingCheckNet()
    {
        try
        {
            using var ping = new Ping();
            var pr = ping.Send("www.baidu.com");
            return pr.Status == IPStatus.Success;
        }
        catch (Exception ex) when (ex is PingException or SocketException)
        {
            return false;
        }
    }

    /// <summary>
    /// 获取 Windows 报告的网络连接状态，不保证特定服务可达。
    /// </summary>
    public static bool IsNetworkAvailable()
    {
        return Win32ApiConfigHelper.InternetGetConnectedState(out _, 0);
    }
}
