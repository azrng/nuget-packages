using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Common.Windows.Core.Test;

public class NetworkTest
{
    [Fact]
    public async Task Probes_ValidateInputsBeforeConnecting()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => NetWorkHelper.PingAsync(" ", TimeSpan.FromSeconds(1)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => NetWorkHelper.PingAsync("localhost", TimeSpan.Zero));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            NetWorkHelper.CheckTcpConnectionAsync("localhost", 65536, TimeSpan.FromSeconds(1)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            NetWorkHelper.CheckTcpConnectionAsync("localhost", 1, TimeSpan.FromMilliseconds(-1)));
    }

    [Fact]
    public async Task Probes_PropagateCallerCancellation()
    {
        var token = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            NetWorkHelper.CheckTcpConnectionAsync("localhost", 80, TimeSpan.FromSeconds(1), token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            NetWorkHelper.PingAsync("localhost", TimeSpan.FromSeconds(1), token));
    }

    [Fact]
    public async Task Probe_DistinguishesExpiredDeadlineFromCallerCancellation()
    {
        static async Task<bool> WaitForToken(CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite, token);
            return true;
        }

        Assert.False(await NetWorkHelper.ProbeAsync("localhost", TimeSpan.FromMilliseconds(50),
            CancellationToken.None, WaitForToken).WaitAsync(TimeSpan.FromSeconds(5)));
        using var caller = new CancellationTokenSource();
        var pending = NetWorkHelper.ProbeAsync("localhost", TimeSpan.FromSeconds(5), caller.Token, WaitForToken);
        caller.Cancel();
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(caller.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task Probe_OnlyTreatsNetworkErrorsAsUnreachable()
    {
        var timeout = TimeSpan.FromSeconds(1);
        Assert.False(await NetWorkHelper.ProbeAsync("localhost", timeout, default,
            _ => throw new SocketException((int)SocketError.ConnectionRefused)));
        Assert.False(await NetWorkHelper.ProbeAsync("localhost", timeout, default,
            _ => throw new PingException("模拟本机网络错误")));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NetWorkHelper.ProbeAsync("localhost", timeout, default, _ => throw new InvalidOperationException()));
    }

    [Theory]
    [InlineData(TimeSpan.TicksPerMillisecond - 1)]
    [InlineData(2147483648L * TimeSpan.TicksPerMillisecond)]
    public async Task Probes_RejectTimeoutOutsideSupportedRange(long ticks)
    {
        var timeout = TimeSpan.FromTicks(ticks);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => NetWorkHelper.PingAsync("localhost", timeout));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            NetWorkHelper.CheckTcpConnectionAsync("localhost", 80, timeout));
    }

    [LocalWindowsFact]
    public void Adapters_ExposeTheLocalNetworkInterfacesAndPhysicalAddresses()
    {
        var expected = NetworkInterface.GetAllNetworkInterfaces();
        var actual = NetWorkHelper.GetNetworkAdapters().ToDictionary(item => item.Id);
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Length, actual.Count);
        foreach (var adapter in expected)
        {
            Assert.True(actual.TryGetValue(adapter.Id, out var item));
            Assert.Equal(adapter.NetworkInterfaceType, item.Type);
            Assert.Equal(adapter.OperationalStatus, item.Status);
            Assert.True(adapter.GetPhysicalAddress().ToString() == item.MacAddress);
            var properties = adapter.GetIPProperties();
            var addresses = properties.UnicastAddresses.Select(address => address.Address)
                .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork);
            var gateways = properties.GatewayAddresses.Select(gateway => gateway.Address)
                .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork && !ip.Equals(IPAddress.Any));
            Assert.True(addresses.SequenceEqual(item.IPv4Addresses));
            Assert.True(gateways.SequenceEqual(item.IPv4Gateways));
        }
    }

    [LocalWindowsFact]
    public void LocalAddressesAndGateway_OnlyUseActiveNonLoopbackAdapters()
    {
        var active = NetWorkHelper.GetNetworkAdapters()
            .Where(item => item.Status == OperationalStatus.Up && item.Type != NetworkInterfaceType.Loopback).ToList();
        var addresses = NetWorkHelper.GetLocalIPv4Addresses();
        var expected = active.SelectMany(item => item.IPv4Addresses)
            .Where(ip => !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any)).ToHashSet();
        Assert.Equal(expected.Count, addresses.Count);
        Assert.True(expected.SetEquals(addresses));
        var first = active.SelectMany(item => item.IPv4Gateways).FirstOrDefault();
        Assert.True(Equals(first, NetWorkHelper.GetDefaultGateway()));
    }

    [Fact]
    public async Task Tcp_UsesOnlyLocalListenerAndHandlesRefusal()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            Assert.True(await NetWorkHelper.CheckTcpConnectionAsync("127.0.0.1", port, TimeSpan.FromSeconds(3)));
        }
        finally
        {
            listener.Stop();
        }

        Assert.False(await NetWorkHelper.CheckTcpConnectionAsync("127.0.0.1", port, TimeSpan.FromSeconds(3)));
    }

    [Fact]
    public async Task Ping_LocalLoopbackSucceeds()
    {
        Assert.True(await NetWorkHelper.PingAsync("127.0.0.1", TimeSpan.FromSeconds(3)));
    }
}
