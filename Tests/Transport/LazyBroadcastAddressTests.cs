using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// Resolving the broadcast address throws on a host with several IPv4 interfaces when no
/// localEndpointIp selects one. Only a broadcast needs that address, so it must not keep a client
/// that never broadcasts from starting (#236).
/// </summary>
public class LazyBroadcastAddressTests
{
    /// <summary>
    /// Opens real sockets: the shared port is taken by any free one, so a BACnet tool running on the
    /// test host does not get in the way.
    /// </summary>
    private sealed class AmbiguousInterfaceTransport() : BacnetIpUdpProtocolTransport(0)
    {
        public int Resolved { get; private set; }

        protected override BacnetAddress _GetBroadcastAddress()
        {
            Resolved++;
            throw new InvalidOperationException("ambiguous broadcast interface");
        }
    }

    /// <summary>A host whose broadcast address resolves, as with a single interface.</summary>
    private sealed class SingleInterfaceTransport() : BacnetIpUdpProtocolTransport(0)
    {
        public int Resolved { get; private set; }

        protected override BacnetAddress _GetBroadcastAddress()
        {
            Resolved++;
            Convert(new Net.IPEndPoint(Net.IPAddress.Parse("192.168.1.255"), SharedPort), out var broadcast);
            broadcast.net = 0xFFFF;
            return broadcast;
        }
    }

    [Fact]
    public void A_client_starts_without_resolving_the_broadcast_address()
    {
        var transport = new AmbiguousInterfaceTransport();
        using var client = new BacnetClient(transport);

        client.Start();

        Assert.Equal(0, transport.Resolved);
        // the first broadcast is where an ambiguous interface surfaces
        Assert.Throws<InvalidOperationException>(() => client.WhoIs());
        Assert.Equal(1, transport.Resolved);
    }

    [Fact]
    public void Activating_the_BBMD_service_resolves_the_broadcast_address()
    {
        var transport = new AmbiguousInterfaceTransport();
        using var client = new BacnetClient(transport);
        client.Start();

        // a BBMD broadcasts what it forwards, so it fails at configuration, not on a forwarded message
        Assert.Throws<InvalidOperationException>(() => transport.Bvlc.AddBBMDPeer(null, null));
        Assert.Equal(1, transport.Resolved);
    }

    [Fact]
    public void A_remote_WhoIs_is_sent_without_resolving_the_broadcast_address()
    {
        using var bbmd = new Net.Sockets.UdpClient(new Net.IPEndPoint(Net.IPAddress.Loopback, 0));
        bbmd.Client.ReceiveTimeout = 5000;
        var bbmdPort = ((Net.IPEndPoint)bbmd.Client.LocalEndPoint).Port;

        var transport = new AmbiguousInterfaceTransport();
        using var client = new BacnetClient(transport);
        client.Start();

        client.RemoteWhoIs("127.0.0.1", bbmdPort);

        Net.IPEndPoint sender = null;
        var frame = bbmd.Receive(ref sender);
        Assert.Equal(0, transport.Resolved);
        // BVLC Distribute-Broadcast-To-Network, NPDU to the global broadcast
        // (DNET 0xFFFF, DLEN 0, hop count 255), unconfirmed Who-Is
        Assert.Equal(Convert.FromHexString("8109000c" + "0120ffff00ff" + "1008"), frame);
    }

    [Fact]
    public void Activating_the_BBMD_service_succeeds_when_the_broadcast_address_resolves()
    {
        var transport = new SingleInterfaceTransport();
        using var client = new BacnetClient(transport);
        client.Start();

        var error = Record.Exception(() => transport.Bvlc.AddBBMDPeer(null, null));

        Assert.Null(error);
        Assert.Equal(1, transport.Resolved);
    }
}
