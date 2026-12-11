using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>
/// What a WebTransport client may learn (NFR-019, ADR-0207 layer 2): behind a refused login, a path the server does
/// not accept, an authentication policy that fails with a planted path, user name and message, and a payload past
/// the limit, no byte the client receives - stream data, datagrams, connection-close reasons or decoded header
/// fields - holds a planted value.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string FailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    // Everything the server sent: the data of every stream, every datagram, every connection-close reason, and the
    // header fields of the answer on the CONNECT stream.
    private static byte[] EverythingReceived(Http3TestQuicClient client)
    {
        var frames = client.Quic.FramesReceived.Values.SelectMany(list => list.ToArray()).ToArray();
        var bytes = new List<byte>();
        foreach (var frame in frames)
        {
            switch (frame)
            {
                case QuicStreamFrame stream:
                    bytes.AddRange(stream.Data.ToArray());
                    break;
                case QuicDatagramFrame datagram:
                    bytes.AddRange(datagram.Data.ToArray());
                    break;
                case QuicConnectionCloseFrame close:
                    bytes.AddRange(close.ReasonPhrase.ToArray());
                    break;
            }
        }

        if (client.StreamSent(0).Data.Length == 0)
        {
            return [.. bytes];
        }

        var response = client.Response(0);
        bytes.AddRange(Encoding.UTF8.GetBytes(string.Join("\n", response.Fields)));

        return [.. bytes];
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectWithAWrongLoginNamingAPlantedUser_SendsNoPlantedValue()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, authenticationPolicy: new UnitTestAuthenticationPolicy(allowAnonymous: false));
        var login = "Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(PlantedPeerSecrets.UserName + ":pw"));

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/echo", ("authorization", login));
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("403", response.Status);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)), "A refused login told the client a planted value.");
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectWithNoLogin_SendsNoPlantedValue()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, authenticationPolicy: new UnitTestAuthenticationPolicy(allowAnonymous: false));

        var response = await UnitTestWebTransport.ConnectAsync(client, Token);
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("401", response.Status);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)));
    }

    [TestMethod]
    public async Task ServeSessionAsync_ConnectToAPathThatIsNotAccepted_SendsNoPlantedValue()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        var response = await UnitTestWebTransport.ConnectAsync(client, Token, "/missing");
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("405", response.Status);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)));
    }

    [TestMethod]
    public async Task ServeSessionAsync_AuthenticationPolicyFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, authenticationPolicy: new FailingAuthenticationPolicy(new IOException(FailureText)));

        client.Send(0, UnitTestWebTransport.Connect(client));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0 || client.ResetCode(0) is not null || client.HasClosed(), Token);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)), "A failing policy's text reached the client.");
    }

    [TestMethod]
    public async Task ServeStreamAsync_PayloadPastTheUploadLimit_SendsNoPlantedValue()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, limits: ExchangeLimits.Default with { MaxUploadBytes = 4 });
        await UnitTestWebTransport.OpenSessionAsync(client, Token);

        client.Send(4, Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex + "61626364"));
        await client.UntilAsync(() => client.StreamSent(0).Fin && client.ResetCode(4) is not null, Token);

        Assert.IsGreaterThanOrEqualTo(0, Encoding.ASCII.GetString(EverythingReceived(client)).IndexOf("session data limit reached", StringComparison.Ordinal));
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)));
    }

    private sealed class FailingAuthenticationPolicy(Exception failure) : IAuthenticationPolicy, IHttpAuthenticationSession
    {
        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) => throw failure;

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => this;

        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) => throw failure;
    }
}
