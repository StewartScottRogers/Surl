using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// What a SignalR client may learn (NFR-019, ADR-0207 layer 2): behind a refused login, an unknown hub or method, a
/// hub method that fails, a connection that fails with a planted path, user name and message, and a body past the
/// limit, no byte the client receives holds a planted value.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private static readonly string PlantedBasicLogin =
        "Authorization: Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(PlantedPeerSecrets.UserName + ":pw"));

    private static async Task<byte[]> SendAsync(SignalRServerHarness harness, string request)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        await harness.Server.ServeAsync(connection, harness.Context());

        return connection.WrittenBytes;
    }

    private static string Request(string method, string target, string field) =>
        $"{method} {target} HTTP/1.1\r\nHost: 127.0.0.1:5000\r\n{field}\r\nConnection: close\r\n\r\n";

    [TestMethod]
    public async Task ServeAsync_NegotiateWithAWrongLoginNamingAUser_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness();

        var written = await SendAsync(harness, Request("POST", "/chat/negotiate?negotiateVersion=1", PlantedBasicLogin));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
        Assert.StartsWith("HTTP/1.1 401", Encoding.ASCII.GetString(written));
    }

    [TestMethod]
    public async Task ServeAsync_NegotiateWithAForbiddenToken_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness();

        var written = await SendAsync(harness, Request("POST", "/chat/negotiate?negotiateVersion=1", "Authorization: Bearer " + UnitTestBearerAuthenticationPolicy.ForbiddenToken));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task ServeAsync_RequestForAnotherHub_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness();

        var written = await SendAsync(harness, Request("POST", "/nowhere/negotiate?negotiateVersion=1", SignalRServerHarness.BearerField));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task ServeAsync_PollForAConnectionThatIsNotThere_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness();

        var written = await SendAsync(harness, Request("GET", "/chat?id=missing", SignalRServerHarness.BearerField));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
    }

    [TestMethod]
    public async Task RunAsync_ConnectionFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness);

        client.Connection.FailNextRead(new IOException($"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}"));
        await client.Serving.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.Connection.WrittenBytes), "A failed connection's text reached the client.");
    }

    [TestMethod]
    public async Task RunAsync_HubMethodThatFailsAndOneThatIsUnknown_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness();
        var client = await SignalRHubClient.ConnectAsync(harness);

        client.SendRecords(
            "{\"type\":1,\"invocationId\":\"1\",\"target\":\"Fail\",\"arguments\":[]}",
            "{\"type\":1,\"invocationId\":\"2\",\"target\":\"NoSuchMethod\",\"arguments\":[]}");
        var records = await client.WaitForRecordsAsync(3);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.Connection.WrittenBytes));
        Assert.IsFalse(records.Any(record => PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(record))));
    }

    [TestMethod]
    public async Task ServeAsync_PostPastTheMessageLimit_SendsNoPlantedValue()
    {
        var harness = new SignalRServerHarness { DefaultLimits = ExchangeLimits.Default with { MaxMessageBytes = 2 } };
        var negotiated = harness.Connections.Negotiate(string.Empty, true, TimeSpan.FromSeconds(30), new UnitTestIdentifierRandom(1))!;
        harness.Connections.TakeUp(negotiated.UpgradeId, string.Empty, out _);
        negotiated.HttpTransport = new SignalRHttpTransportState(new SignalRPostedPayloads(), null);

        var written = await SendAsync(
            harness,
            $"POST /chat?id={negotiated.UpgradeId} HTTP/1.1\r\nHost: 127.0.0.1:5000\r\n{SignalRServerHarness.BearerField}\r\nContent-Length: 3\r\nConnection: close\r\n\r\nabc");

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(written));
        Assert.StartsWith("HTTP/1.1 413", Encoding.ASCII.GetString(written));
    }
}
