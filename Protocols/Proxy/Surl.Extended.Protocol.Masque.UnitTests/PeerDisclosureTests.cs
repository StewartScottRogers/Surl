using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.Masque;

/// <summary>
/// What a MASQUE client may learn (NFR-019, ADR-0207 layer 2; ADR-0216 decision 7): behind a refused login, a path the
/// proxy does not serve, an authentication policy that fails with a planted path, user name and message, and an origin
/// connector that fails with the same text, no byte the client receives - stream data, datagrams, connection-close reasons or
/// decoded header fields - holds a planted value, and every refusal's body is empty.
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

        if (client.StreamSent(0).Data.Length > 0)
        {
            bytes.AddRange(Encoding.UTF8.GetBytes(string.Join("\n", client.Response(0).Fields)));
        }

        return [.. bytes];
    }

    [TestMethod]
    public async Task Connect_WrongLoginNamingAPlantedUser_SendsNoPlantedValueAndNoBody()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication());
        var login = "Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(PlantedPeerSecrets.UserName + ":pw"));

        var response = await UnitTestMasque.ConnectAsync(client, Token, extra: ("proxy-authorization", login));
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("403", response.Status);
        Assert.IsEmpty(client.Response(0).Body);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)), "A refused login told the client a planted value.");
    }

    [TestMethod]
    public async Task Connect_NoLogin_SendsNoPlantedValueAndNoBody()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new UnitTestScriptedAuthentication());

        var response = await UnitTestMasque.ConnectAsync(client, Token);
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("407", response.Status);
        Assert.IsEmpty(client.Response(0).Body);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)));
    }

    [TestMethod]
    public async Task Connect_ToAPathOutsideTheTemplates_SendsNoPlantedValueAndNoBody()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token);

        var response = await UnitTestMasque.ConnectAsync(client, Token, "/" + PlantedPeerSecrets.UserName);
        await client.UntilAsync(() => client.Response(0).Fin, Token);

        Assert.AreEqual("404", response.Status);
        Assert.IsEmpty(client.Response(0).Body);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)), "A path the proxy does not serve was echoed back.");
    }

    [TestMethod]
    public async Task Connect_AuthenticationPolicyFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue()
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, authenticationPolicy: new FailingAuthenticationPolicy(new IOException(FailureText)));

        client.Send(0, UnitTestMasque.Connect(client));
        await client.UntilAsync(() => client.StreamSent(0).Data.Length > 0 || client.ResetCode(0) is not null || client.HasClosed(), Token);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)), "A failing policy's text reached the client.");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the seam refuses with a planted message")]
    [DataRow(true, DisplayName = "the seam throws a planted message")]
    public async Task Connect_OriginConnectorFailingWithPlantedText_SendsNoPlantedValueAndNoBody(bool throwsAnotherException)
    {
        using var client = new Http3TestQuicClient(UnitTestMasque.ClientOfferingDatagramFrames);
        _ = await UnitTestMasque.StartAsync(client, Token, new PlantedFailureUdpOriginConnector(throwsAnotherException));

        client.Send(0, UnitTestMasque.Connect(client));
        await client.UntilAsync(() => client.Response(0).Fin || client.ResetCode(0) is not null || client.HasClosed(), Token);

        if (client.StreamSent(0).Data.Length > 0)
        {
            Assert.IsEmpty(client.Response(0).Body);
        }

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(EverythingReceived(client)), "A failing origin connector's text reached the client.");
    }

    private sealed class FailingAuthenticationPolicy(Exception failure) : IAuthenticationPolicy, IHttpAuthenticationSession
    {
        public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken) => throw failure;

        public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => this;

        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) => throw failure;
    }

    private sealed class PlantedFailureUdpOriginConnector(bool throwsAnotherException) : IUdpOriginConnector
    {
        public ValueTask<IUdpOriginFlow> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken) =>
            throwsAnotherException
                ? throw new IOException(FailureText)
                : throw new OriginConnectionException(OriginConnectionFailure.Unreachable, FailureText, new IOException(FailureText));
    }
}
