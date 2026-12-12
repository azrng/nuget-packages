using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;

namespace Common.Windows.Core;

/// <summary>
/// 本机网卡信息，包含已禁用或断开的适配器。
/// </summary>
/// <param name="Id">网卡标识。</param>
/// <param name="Name">网卡名称。</param>
/// <param name="Type">网络接口类型。</param>
/// <param name="Status">采集时的运行状态。</param>
/// <param name="MacAddress">无分隔符的硬件地址，未分配时为空字符串。</param>
/// <param name="IPv4Addresses">本机 IPv4 单播地址。</param>
/// <param name="IPv4Gateways">此网卡配置的 IPv4 网关。</param>
public sealed record NetworkAdapterInfo(
    string Id,
    string Name,
    NetworkInterfaceType Type,
    OperationalStatus Status,
    string MacAddress,
    IReadOnlyList<IPAddress> IPv4Addresses,
    IReadOnlyList<IPAddress> IPv4Gateways);
