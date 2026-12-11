using System.Net;
using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Extended.Protocol.Xmpp.UnitTests.XmppLoginScript;

namespace Surl.Extended.Protocol.Xmpp.UnitTests;

/// <summary>
/// What a peer may learn (NFR-019, ADR-0207 layer 2): behind the XMPP server's failure paths - a refused
/// SASL login, a refused or unknown element, a fault in the login check or the fault plan carrying a
/// planted path, user name, message and version, and a limit refusal - no byte it writes holds a value of
/// <see cref="PlantedPeerSecrets"/>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string Planted = $"{PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.VersionString}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RefusedSaslLogin_TellsThePeerNothingPlanted()
    {
        var wrongPassword = await ServeAsync(Options(PlainPolicy()), ExchangeLimits.Default, ClientHeader, Auth("PLAIN", Base64("\0user\0wrong")), Close);
        var unknownMechanism = await ServeAsync(Options(PlainPolicy()), ExchangeLimits.Default, ClientHeader, Auth("NOSUCH", string.Empty), Close);

        AssertNothingPlanted(wrongPassword);
        AssertNothingPlanted(unknownMechanism);
    }

    [TestMethod]
    public async Task UnknownElementMalformedXmlAndMissingRecipient_TellThePeerNothingPlanted()
    {
        var loggedIn = new[] { ClientHeader, Auth("PLAIN", PlainUserPencil), ClientHeader };

        foreach (var chunk in new[]
        {
            "<nosuch xmlns='urn:planted:none'/>",
            "<iq type='get' id='a1' to='nobody@im.example.com'><query xmlns='jabber:iq:version'/></iq>",
            "<message to='nobody@im.example.com' type='chat'><body>hi</body></message>",
            "<iq id='b1' type='set'><bind xmlns='urn:ietf:params:xml:ns:xmpp-bind'><resource>a b</resource></bind></iq>",
            "<message><<<",
        })
        {
            AssertNothingPlanted(await ServeAsync(Options(PlainPolicy()), ExchangeLimits.Default, [.. loggedIn, chunk, Close]));
        }
    }

    [TestMethod]
    public async Task LoginCheckThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(ClientHeader, Auth("PLAIN", PlainUserPencil));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new XmppServer(Options(new ThrowingPolicy())).ServeAsync(connection, Context()));

        AssertNothingPlanted(Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task FaultPlanThatThrowsPlantedValues_TellsThePeerNothingPlanted()
    {
        var connection = NewConnection(ClientHeader, Auth("PLAIN", PlainUserPencil), ClientHeader,
            "<iq id='wy2xa82b4' type='set'><bind xmlns='urn:ietf:params:xml:ns:xmpp-bind'><resource>balcony</resource></bind></iq>",
            "<message to='user@im.example.com'><body>hi</body></message>");

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new XmppServer(Options(PlainPolicy())).ServeAsync(connection, Context() with { Faults = new ThrowingFaultPlan() }));

        AssertNothingPlanted(Encoding.UTF8.GetString(connection.WrittenBytes));
    }

    [TestMethod]
    public async Task LimitRefusals_TellThePeerNothingPlanted()
    {
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 10000 };
        var oversized = await ServeAsync(
            Options(PlainPolicy()), limits, ClientHeader, "<message><body>", new string('x', 4000), new string('x', 4000), new string('x', 4000), "</body></message>");
        var refusal = new UnitTestXmppClientConnection();
        await new XmppServer(new XmppServerOptions { RandomSource = new CountingRandomSource() })
            .WriteRefusalAsync(refusal, ConnectionRefusal.TooManyConnections, TestContext.CancellationToken);

        AssertNothingPlanted(oversized);
        AssertNothingPlanted(refusal.Written);
    }

    private async Task<string> ServeAsync(XmppServerOptions options, ExchangeLimits limits, params string[] chunks)
    {
        var connection = NewConnection(chunks);
        await new XmppServer(options).ServeAsync(connection, Context() with { Limits = limits });
        return Encoding.UTF8.GetString(connection.WrittenBytes);
    }

    private static InMemoryConnection NewConnection(params string[] chunks) => new(
        chunks.Select(chunk => (ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(chunk)),
        new IPEndPoint(IPAddress.Loopback, 5223),
        initialTlsSession: InMemoryConnection.DefaultUpgradeTlsSession);

    private ExchangeContext Context() => new(
        1,
        new ListenUrl("xmpps", "im.example.com", 5223).WithBoundPort(5223),
        new IPEndPoint(IPAddress.Loopback, 5223),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        TestContext.CancellationToken);

    private static void AssertNothingPlanted(string written)
    {
        Assert.IsNotEmpty(written);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(written)), "A planted value reached the peer: " + written);
    }

    private sealed class ThrowingPolicy : ISaslAuthenticationPolicy
    {
        public IReadOnlyList<string> GetSaslMechanisms(SaslOfferRequest request) => ["PLAIN"];

        public ISaslExchange StartSaslExchange(SaslExchangeStart start) => throw new InvalidOperationException(Planted);
    }

    private sealed class ThrowingFaultPlan : IFaultPlan
    {
        public ValueTask<FaultRule?> FindAsync(FaultPoint point, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(Planted);
    }
}
