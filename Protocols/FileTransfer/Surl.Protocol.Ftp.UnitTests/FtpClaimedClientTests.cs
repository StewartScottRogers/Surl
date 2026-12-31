using System.Net;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Ftp.FtpTestExchange;

namespace Surl.Protocol.Ftp;

/// <summary>
/// Behind the PROXY protocol the client address is whatever the peer claims, so every data-connection check
/// keeps the real peer (ADR-0239, section 4; BL-3191): a claimed address must never make the server dial it.
/// </summary>
[TestClass]
public sealed class FtpClaimedClientTests
{
    private const string NotYourAddress = "501 Address must be your own, port 1024 or above\r\n";

    private static readonly IPEndPoint Claimed = new(IPAddress.Parse("192.0.2.1"), 56324);
    private static readonly IPEndPoint RealPeer = new(IPAddress.Loopback, 50000);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task PassiveListener_IsStartedForTheRealPeerNotTheClaimedOne()
    {
        var dataConnections = new InMemoryDataConnections().ScriptPassiveListener(new IPEndPoint(IPAddress.Loopback, 50100), null);

        await ServeClaimingAsync("EPSV\r\n", dataConnections);

        Assert.AreEqual(RealPeer, dataConnections.PassiveRequests.Single().ControlRemote);
    }

    [TestMethod]
    [DataRow("EPRT |1|192.0.2.1|50200|")]
    [DataRow("PORT 192,0,2,1,195,200")]
    public async Task ActiveTargetNamingTheClaimedAddress_IsRefusedAndNeverDialled(string command)
    {
        var dataConnections = new InMemoryDataConnections();

        var written = await ServeClaimingAsync(command + "\r\nRETR a.txt\r\n", dataConnections);

        StringAssert.StartsWith(written, NotYourAddress);
        Assert.IsEmpty(dataConnections.ActiveRequests);
    }

    [TestMethod]
    [DataRow("EPRT |1|127.0.0.1|50200|")]
    [DataRow("PORT 127,0,0,1,195,200")]
    public async Task ActiveTargetNamingTheRealPeer_IsDialledFromTheRealPeer(string command)
    {
        var dataConnections = new InMemoryDataConnections().ScriptActiveConnection(new InMemoryConnection([]));

        await ServeClaimingAsync(command + "\r\nRETR a.txt\r\n", dataConnections);

        var request = dataConnections.ActiveRequests.Single();
        Assert.AreEqual(RealPeer, request.ControlRemote);
        Assert.AreEqual(IPAddress.Loopback, request.Target.Address);
    }

    // The exchange as the engine makes it behind a header: the claimed client on the connection and the
    // context, the real peer beside it.
    private async Task<string> ServeClaimingAsync(string commands, InMemoryDataConnections dataConnections)
    {
        var control = new InMemoryConnection(Ascii(AnonymousLogin + commands), remoteEndPoint: Claimed);
        var context = Context(new ManualTimeProvider(), TestContext.CancellationToken, dataConnections: dataConnections) with
        {
            RemoteEndPoint = Claimed,
            TransportRemoteEndPoint = RealPeer,
        };

        await Server().ServeAsync(control, context);

        return Text(control.WrittenBytes)[(Greeting + AnonymousLoginReplies).Length..];
    }
}
