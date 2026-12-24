using System.Net.Sockets;
using Surl.Protocol.Abstractions;
using static Surl.Core.InMemoryConnectionWaits;

namespace Surl.Core;

// ADR-0207, Amendment 6: a transport failure's message is fixed text a server may read, and the
// operator's log also says why. The exceptions here have the shape Surl.Networking throws.
public sealed partial class ServingEngineTests
{
    [TestMethod]
    public async Task ServeAsync_AcceptThatFails_NotesWhyOutsideAnyExchange()
    {
        var cause = new SocketException((int)SocketError.NetworkDown);
        var factory = new FakeListenerFactory();
        var logs = new FakeExchangeLogFactory();
        var engine = CreateEngine(factory, new ManualTimeProvider(), logs, new FakeConnectionProtocolServer("http"));
        var serving = engine.ServeAsync([Http], CancellationToken.None);

        factory.ListenerFor(Http).FailNextAccept(new IOException("The accept failed.", cause));
        await Assert.ThrowsExactlyAsync<IOException>(() => serving.WaitAsync(Patience.Timeout));

        Assert.AreEqual(
            $"Accepting on http://127.0.0.1:8080/ failed: The accept failed. Cause: {cause.Message}",
            logs.NotesOutsideExchanges.Single());
    }

    [TestMethod]
    public async Task ServeAsync_DatagramReceiveLoopThatFails_NotesWhyOutsideAnyExchange()
    {
        var factory = new FakeListenerFactory();
        var logs = new FakeExchangeLogFactory();
        var engine = CreateEngine(factory, new ManualTimeProvider(), logs, new FakeDatagramProtocolServer("tftp"));
        var serving = engine.ServeAsync([Tftp69], CancellationToken.None);

        factory.DatagramListenerFor(Tftp69).FailNextAccept(
            new IOException("The datagram receive loop failed.", new InvalidOperationException("planted reason")));
        await Assert.ThrowsExactlyAsync<IOException>(() => serving.WaitAsync(Patience.Timeout));

        Assert.AreEqual(
            "Accepting on tftp://127.0.0.1:40000/ failed: The datagram receive loop failed. Cause: planted reason",
            logs.NotesOutsideExchanges.Single());
    }

    [TestMethod]
    public async Task ServeAsync_ServerThatLetsATransportFailureEscape_NotesWhyWithTheThrownMessage()
    {
        var cause = new SocketException((int)SocketError.NetworkDown);
        using var harness = new Harness(
            limits: null,
            "http",
            serve: (_, _) => throw new IOException("The send side could not be shut down.", cause));
        var connection = HeldConnection(PeerAddress(1));
        harness.Listener.Connect(connection);
        await harness.Server.Inner.NextExchangeAsync();
        await WaitUntilDisposedAsync(connection);

        CollectionAssert.Contains(
            harness.Logs.LogOf(1).Notes.ToList(),
            "Exchange 1 ended because the protocol server threw IOException: "
                + $"The send side could not be shut down. Cause: {cause.Message}");
        await harness.StopAsync();
    }

    [TestMethod]
    public async Task ServeAsync_RefusalWriterWhoseHalfCloseFails_NotesWhy()
    {
        var cause = new SocketException((int)SocketError.NetworkDown);
        using var harness = new Harness(
            OneConnection, "http", (_, _, _) => throw new IOException("The send side could not be shut down.", cause));
        harness.Listener.Connect(HeldConnection(PeerAddress(1)));
        await harness.Server.Inner.NextExchangeAsync();

        var refused = HeldConnection(PeerAddress(2));
        harness.Listener.Connect(refused);
        await WaitUntilDisposedAsync(refused);

        CollectionAssert.Contains(
            harness.Logs.NotesOutsideExchanges.ToList(),
            "The refusal for 10.0.0.2:50000 could not be written (IOException: "
                + $"The send side could not be shut down. Cause: {cause.Message}); closing the connection gracefully.");
        await harness.StopAsync();
    }
}
