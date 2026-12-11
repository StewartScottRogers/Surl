using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Socks.SocksTestKit;

namespace Surl.Protocol.Socks;

/// <summary>
/// NFR-019, ADR-0207 layer 2: the SOCKS server (socks4, socks4a, socks5, socks5h) plants a path, a user name,
/// an exception message and a version string behind its failure paths - a refused login, an origin it cannot
/// reach, an origin connector that throws, and a request that outlasts the head timeout - and sends the peer
/// none of them. A SOCKS proxy has no object of its own, so "missing object" is the unreachable origin.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly byte[] Socks5LoginAsPlantedUser =
    [
        0x05, 0x01, 0x02,
        0x01, (byte)PlantedPeerSecrets.UserName.Length, .. Latin1Bytes(PlantedPeerSecrets.UserName), 0x01, (byte)'x',
    ];

    [TestMethod]
    [DataRow("socks4")]
    [DataRow("socks4a")]
    public async Task Socks4_OriginNotReachable_SendsNoPlantedValue(string scheme)
    {
        var client = ConnectionOf(Socks4Request(0x01, 8080, [127, 0, 0, 1], PlantedPeerSecrets.UserName));
        var origins = new InMemoryOriginConnector().ScriptFailure("127.0.0.1", 8080, OriginConnectionFailure.Refused);

        await ServeAsync(client, origins, scheme);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.WrittenBytes));
    }

    [TestMethod]
    [DataRow("socks5")]
    [DataRow("socks5h")]
    public async Task Socks5_LoginRefused_SendsNoPlantedValue(string scheme)
    {
        var client = HeldOpenConnectionOf(Socks5LoginAsPlantedUser);

        await ServeAsync(client, new InMemoryOriginConnector(), scheme, new ScriptedProxyAccounts());

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.WrittenBytes));
    }

    [TestMethod]
    public async Task Socks5_OriginNotReachable_SendsNoPlantedValue()
    {
        var client = ConnectionOf([0x05, 0x01, 0x00], Socks5DomainRequest("origin.test", 8080));
        var origins = new InMemoryOriginConnector().ScriptFailure("origin.test", 8080, OriginConnectionFailure.HostNotFound);

        await ServeAsync(client, origins, "socks5h");

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.WrittenBytes));
    }

    [TestMethod]
    [DataRow("socks4")]
    [DataRow("socks5")]
    public async Task OriginConnectorThatThrowsPlantedText_SendsNoPlantedValue(string scheme)
    {
        var client = scheme == "socks5"
            ? ConnectionOf([0x05, 0x01, 0x00], Socks5DomainRequest("origin.test", 8080))
            : ConnectionOf(Socks4Request(0x01, 8080, [127, 0, 0, 1], PlantedPeerSecrets.UserName));

        try
        {
            await ServeAsync(client, new ThrowingOriginConnector(), scheme);
        }
        catch (InvalidOperationException)
        {
            // The fault may reach the host, which closes the connection; what matters is what the peer was sent.
        }

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.WrittenBytes));
    }

    [TestMethod]
    [DataRow("socks4")]
    [DataRow("socks5")]
    public async Task RequestThatOutlastsTheHeadTimeout_SendsNoPlantedValue(string scheme)
    {
        var client = HeldOpenConnectionOf(scheme == "socks4" ? [0x04, 0x01] : [0x05, 0x01]);
        var context = Context(new RecordingExchangeLog(), TimeProvider.System, scheme: scheme) with
        {
            Limits = ExchangeLimits.Default with { HeadTimeout = TimeSpan.FromMilliseconds(50) },
        };

        await new SocksProtocolServer(new InMemoryOriginConnector(), new ScriptedProxyAccounts()).ServeAsync(client, context);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.WrittenBytes));
    }

    private sealed class ThrowingOriginConnector : IOriginConnector
    {
        public ValueTask<IConnection> ConnectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(PlantedPeerSecrets.ExceptionMessage + PlantedPeerSecrets.WindowsPath + PlantedPeerSecrets.UserName);
    }
}
