#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Common.Windows.Core;

/// <summary>
/// 读取本机网络配置，检查单个目标的连通性。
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

    /// <summary>
    /// 获取本机网卡、运行状态、MAC 地址和 IPv4 配置，包含断开、回环和隧道接口。
    /// </summary>
    public static IReadOnlyList<NetworkAdapterInfo> GetNetworkAdapters()
    {
        var result = new List<NetworkAdapterInfo>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            var properties = adapter.GetIPProperties();
            var addresses = properties.UnicastAddresses.Select(item => item.Address)
                                      .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork).ToArray();
            var gateways = properties.GatewayAddresses.Select(item => item.Address)
                                     .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !ip.Equals(IPAddress.Any))
                                     .ToArray();
            result.Add(new NetworkAdapterInfo(adapter.Id, adapter.Name, adapter.NetworkInterfaceType,
                adapter.OperationalStatus, adapter.GetPhysicalAddress().ToString(), addresses, gateways));
        }

        return result;
    }

    /// <summary>
    /// 获取已启用且运行中的非回环接口的 IPv4 地址，过滤未指定地址和重复地址。
    /// </summary>
    public static IReadOnlyList<IPAddress> GetLocalIPv4Addresses()
    {
        return ActiveAdapters().SelectMany(adapter => adapter.IPv4Addresses)
                               .Where(ip => !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any))
                               .Distinct().ToArray();
    }

    /// <summary>
    /// 返回系统枚举顺序中首个运行中非回环网卡配置的 IPv4 网关，未配置时为 null。
    /// 多网卡环境下不代表特定目标实际选用的路由。
    /// </summary>
    public static IPAddress? GetDefaultGateway()
    {
        return ActiveAdapters().SelectMany(adapter => adapter.IPv4Gateways).FirstOrDefault();
    }

    private static IEnumerable<NetworkAdapterInfo> ActiveAdapters() =>
        GetNetworkAdapters().Where(adapter => adapter.Status == OperationalStatus.Up &&
                                              adapter.Type != NetworkInterfaceType.Loopback);

    /// <summary>
    /// 对指定主机发送一次 Ping。超时、无法解析或未收到成功应答时返回 false，调用方取消时抛出取消异常。
    /// </summary>
    /// <param name="host">主机名或 IP 地址。</param>
    /// <param name="timeout">含解析在内的超时，1 至 Int32.MaxValue 毫秒。</param>
    /// <param name="cancellationToken">调用方取消令牌。</param>
    public static Task<bool> PingAsync(string host, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        return ProbeAsync(host, timeout, cancellationToken, async token =>
        {
            var addresses = await Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
            if (addresses.Length == 0)
                return false;

            using var ping = new Ping();
#if NET8_0_OR_GREATER
            var reply = await ping.SendPingAsync(addresses[0], timeout, cancellationToken: token).ConfigureAwait(false);
#else
            // 旧框架没有接受令牌的 ICMP 重载，限制原生请求时长并允许调用方立即结束等待。
            var reply = await ping.SendPingAsync(addresses[0], (int)timeout.TotalMilliseconds)
                                  .WaitAsync(token).ConfigureAwait(false);
#endif
            return reply.Status == IPStatus.Success;
        });
    }

    /// <summary>
    /// 尝试建立一次 TCP 连接并立即释放。连接被拒、网络不可达或超时返回 false，调用方取消时抛出取消异常。
    /// </summary>
    /// <param name="host">服务主机名或 IP 地址。</param>
    /// <param name="port">服务端口，1 至 65535。</param>
    /// <param name="timeout">含解析在内的超时，1 至 Int32.MaxValue 毫秒。</param>
    /// <param name="cancellationToken">调用方取消令牌。</param>
    public static Task<bool> CheckTcpConnectionAsync(string host, int port, TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));

        return ProbeAsync(host, timeout, cancellationToken, async token =>
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, token).ConfigureAwait(false);
            return true;
        });
    }

    internal static async Task<bool> ProbeAsync(string host, TimeSpan timeout, CancellationToken cancellationToken,
        Func<CancellationToken, Task<bool>> probe)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("主机名不能为空。", nameof(host));
        if (timeout.TotalMilliseconds is < 1 or > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(timeout));

        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            return await probe(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
        catch (Exception ex) when (ex is SocketException or PingException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return false;
        }
    }
}
