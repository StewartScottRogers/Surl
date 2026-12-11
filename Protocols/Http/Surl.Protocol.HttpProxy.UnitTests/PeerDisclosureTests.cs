using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.HttpProxy.ProxyTestKit;

namespace Surl.Protocol.HttpProxy;

/// <summary>
/// NFR-019, ADR-0207 layer 2, for the HTTP proxy server: a path, a user name, an exception message and a version
/// string planted behind the server's failure paths never reach a byte sent to the peer.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string PlantedFailure = PlantedPeerSecrets.ExceptionMessage + " at " + PlantedPeerSecrets.WindowsPath + " and " + PlantedPeerSecrets.PosixPath + " for " + PlantedPeerSecrets.UserName;
    private const string Forward = "GET http://origin.test/a HTTP/1.1\r\nHost: origin.test\r\n\r\n";
    private const string Tunnel = "CONNECT origin.test:443 HTTP/1.1\r\nHost: origin.test:443\r\n\r\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(OriginConnectionFailure.HostNotFound, Forward)]
    [DataRow(OriginConnectionFailure.NotAllowed, Forward)]
    [DataRow(OriginConnectionFailure.Refused, Forward)]
    [DataRow(OriginConnectionFailure.Unreachable, Forward)]
    [DataRow(OriginConnectionFailure.TimedOut, Forward)]
    [DataRow(OriginConnectionFailure.HostNotFound, Tunnel)]
    [DataRow(OriginConnectionFailure.NotAllowed, Tunnel)]
    [DataRow(OriginConnectionFailure.Refused, Tunnel)]
    public async Task OriginThatCannotBeReached_ForAFailureCarryingPlantedValues_SendsNoPlantedValue(OriginConnectionFailure failure, string request)
    {
        var connector = new UnitTestThrowingOriginConnector(new OriginConnectionException(failure, PlantedFailure));

        var connection = await ServeAsync(new HttpProxyProtocolServer(connector), request);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(Forward)]
    [DataRow(Tunnel)]
    public async Task InternalFault_ThrownByTheConnectorWithPlantedValues_SendsNoPlantedValue(string request)
    {
        var connector = new UnitTestThrowingOriginConnector(new IOException(PlantedFailure));

        var connection = await ServeAsync(new HttpProxyProtocolServer(connector), request);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    [DataRow(HttpAuthenticationOutcome.Challenge)]
    [DataRow(HttpAuthenticationOutcome.Forbidden)]
    public async Task RefusedLogin_ByAClientNamingThePlantedUser_SendsNoPlantedValue(HttpAuthenticationOutcome outcome)
    {
        var policy = new UnitTestProxyAuthenticationPolicy { RefusalOutcome = outcome };
        var request = $"GET http://origin.test/a HTTP/1.1\r\nHost: origin.test\r\nProxy-Authorization: Basic {PlantedPeerSecrets.UserName}\r\n\r\n";

        var connection = await ServeAsync(new HttpProxyProtocolServer(new InMemoryOriginConnector(), policy), request);

        AssertNothingPlanted(connection);
    }

    [TestMethod]
    public async Task RequestHeadOverTheLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 20 };

        var connection = await ServeAsync(new HttpProxyProtocolServer(new InMemoryOriginConnector()), Forward, limits);

        AssertNothingPlanted(connection);
    }

    private async Task<InMemoryConnection> ServeAsync(HttpProxyProtocolServer server, string request, ExchangeLimits? limits = null)
    {
        var connection = Connection(request);
        var context = Context(new RecordingExchangeLog(), limits, cancellationToken: TestContext.CancellationToken);

        try
        {
            await server.ServeAsync(connection, context);
        }
        catch (IOException)
        {
            // A connector fault the server does not answer escapes to its host, which closes the connection: the peer
            // is told nothing, and what was written before it is what this class checks.
        }

        return connection;
    }

    private static void AssertNothingPlanted(InMemoryConnection connection) =>
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(connection.WrittenBytes), "A planted value reached the peer: " + Latin1(connection.WrittenBytes));
}
