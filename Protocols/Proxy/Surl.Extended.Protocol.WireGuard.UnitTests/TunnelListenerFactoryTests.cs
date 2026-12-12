using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WireGuard;

[TestClass]
public sealed class TunnelListenerFactoryTests
{
    private readonly WireGuardTunnel tunnel = new(
        WireGuardTestKit.Key(7), [], new FixedWireGuardRandom(), IPAddress.Parse("10.77.0.1"), new ManualTimeProvider(), new CountingIdentifierRandom());

    private IListenerFactory Factory => tunnel.Listeners;

    [TestMethod]
    public async Task StartConnectionListener_NamedPort_BindsItOnTheTunnelAddress()
    {
        await using var listener = await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 80), CancellationToken.None);

        Assert.AreEqual(80, listener.ListenUrl.BoundPort);
        Assert.AreEqual(new IPEndPoint(IPAddress.Parse("10.77.0.1"), 80), listener.BoundEndPoints.Single());
    }

    [TestMethod]
    public async Task StartConnectionListener_PortZero_TakesTheNextFreePortFrom49152Up()
    {
        await using var named = await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 49152), CancellationToken.None);

        await using var first = await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 0), CancellationToken.None);
        await using var second = await Factory.StartConnectionListenerAsync(new ListenUrl("ftp", "10.77.0.1", 0), CancellationToken.None);

        Assert.AreEqual(49153, first.ListenUrl.BoundPort);
        Assert.AreEqual(49154, second.ListenUrl.BoundPort);
    }

    [TestMethod]
    public async Task StartConnectionListener_PortZeroWithEveryEphemeralPortTaken_FailsWithAddressInUse()
    {
        for (int port = TunnelListenerFactory.FirstEphemeralPort; port <= ushort.MaxValue; port++)
        {
            await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", port), CancellationToken.None);
        }

        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 0), CancellationToken.None));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, failure.Failure);
    }

    [TestMethod]
    public async Task StartConnectionListener_PortAlreadyServed_FailsWithAddressInUseUntilTheFirstIsDisposed()
    {
        var first = await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 80), CancellationToken.None);

        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await Factory.StartConnectionListenerAsync(new ListenUrl("ftp", "10.77.0.1", 80), CancellationToken.None));
        await first.DisposeAsync();
        await using var again = await Factory.StartConnectionListenerAsync(new ListenUrl("ftp", "10.77.0.1", 80), CancellationToken.None);

        Assert.AreEqual(ListenerBindFailure.AddressInUse, failure.Failure);
        Assert.AreEqual(new IPEndPoint(IPAddress.Parse("10.77.0.1"), 80), failure.EndPoint);
    }

    [TestMethod]
    [DataRow("127.0.0.1")]
    [DataRow("localhost")]
    [DataRow("10.77.0.2")]
    public async Task StartConnectionListener_HostThatIsNotTheTunnelAddress_IsRefused(string host)
    {
        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await Factory.StartConnectionListenerAsync(new ListenUrl("http", host, 80), CancellationToken.None));

        Assert.AreEqual(ListenerBindFailure.AddressNotAvailable, failure.Failure);
        Assert.IsFalse(tunnel.Listeners.IsTunnelHost(host));
    }

    [TestMethod]
    public void IsTunnelHost_TheTunnelAddress_IsTrue() => Assert.IsTrue(tunnel.Listeners.IsTunnelHost("10.77.0.1"));

    [TestMethod]
    public async Task StartDatagramListener_NamedPort_BindsItOnTheTunnelAddressInAPortSpaceApartFromTcp()
    {
        await using var tcp = await Factory.StartConnectionListenerAsync(new ListenUrl("http", "10.77.0.1", 69), CancellationToken.None);

        await using var udp = await Factory.StartDatagramListenerAsync(new ListenUrl("tftp", "10.77.0.1", 69), CancellationToken.None);

        Assert.AreEqual(69, udp.ListenUrl.BoundPort);
        Assert.AreEqual(new IPEndPoint(IPAddress.Parse("10.77.0.1"), 69), udp.BoundEndPoints.Single());
    }

    [TestMethod]
    public async Task StartDatagramListener_PortZero_TakesTheNextFreePortFrom49152Up()
    {
        await using var named = await Factory.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 49152), CancellationToken.None);

        await using var first = await Factory.StartDatagramListenerAsync(new ListenUrl("tftp", "10.77.0.1", 0), CancellationToken.None);

        Assert.AreEqual(49153, first.ListenUrl.BoundPort);
    }

    [TestMethod]
    public async Task StartDatagramListener_PortAlreadyServedOrEveryEphemeralPortTaken_FailsWithAddressInUse()
    {
        await using var first = await Factory.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 53), CancellationToken.None);
        var taken = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await Factory.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 53), CancellationToken.None));
        for (int port = TunnelListenerFactory.FirstEphemeralPort; port <= ushort.MaxValue; port++)
        {
            await Factory.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", port), CancellationToken.None);
        }

        var exhausted = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await Factory.StartDatagramListenerAsync(new ListenUrl("dns", "10.77.0.1", 0), CancellationToken.None));

        Assert.AreEqual(ListenerBindFailure.AddressInUse, taken.Failure);
        Assert.AreEqual(ListenerBindFailure.AddressInUse, exhausted.Failure);
    }

    [TestMethod]
    public async Task StartDatagramListener_HostThatIsNotTheTunnelAddress_IsRefused()
    {
        var failure = await Assert.ThrowsExactlyAsync<ListenerBindException>(
            async () => await Factory.StartDatagramListenerAsync(new ListenUrl("tftp", "127.0.0.1", 69), CancellationToken.None));

        Assert.AreEqual(ListenerBindFailure.AddressNotAvailable, failure.Failure);
    }

    [TestMethod]
    public async Task Start_NullListenUrl_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await Factory.StartConnectionListenerAsync(null!, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await Factory.StartDatagramListenerAsync(null!, CancellationToken.None));
    }
}
