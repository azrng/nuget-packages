using System.Net;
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
            CancellationToken.None, WaitForToken));
        using var caller = new CancellationTokenSource();
        var pending = NetWorkHelper.ProbeAsync("localhost", TimeSpan.FromSeconds(5), caller.Token, WaitForToken);
        caller.Cancel();
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(caller.Token, exception.CancellationToken);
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
