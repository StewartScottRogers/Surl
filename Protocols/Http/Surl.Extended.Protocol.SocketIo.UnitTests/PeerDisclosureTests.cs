using System.Text;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SocketIo;

/// <summary>
/// What a Socket.IO client may learn (NFR-019, ADR-0207 layer 2): behind a refused login, a namespace or session that
/// is not there, a connection that fails with a planted path, user name and message, and a body past the limit, no
/// byte the client receives holds a planted value.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string FailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    [TestMethod]
    public async Task Connect_LoginNamingAPlantedUserWithAWrongPassword_SendsNoPlantedValue()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness);

        client.SendText($"40{{\"username\":\"{PlantedPeerSecrets.UserName}\",\"password\":\"{PlantedPeerSecrets.ExceptionMessage}\"}}");
        var messages = await client.WaitForMessagesAsync(2);

        Assert.AreEqual("44{\"message\":\"Not authorized\"}", messages[1]);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.Connection.WrittenBytes), "A refused login told the client a planted value.");
        await client.EndAsync();
    }

    [TestMethod]
    public async Task Connect_NamespaceThatIsNotServed_SendsNoPlantedValue()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness);

        client.SendText("40/other,");
        await client.WaitForMessagesAsync(2);

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.Connection.WrittenBytes));
        await client.EndAsync();
    }

    [TestMethod]
    public async Task Get_SessionThatIsNotThere_SendsNoPlantedValue()
    {
        var harness = new SocketIoServerHarness();

        var response = await harness.SendAsync("GET", SocketIoPollingClient.PollingTarget + "&sid=" + new string('x', 20));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(response)));
    }

    [TestMethod]
    public async Task Get_RequestForAnotherPath_SendsNoPlantedValue()
    {
        var harness = new SocketIoServerHarness();

        var response = await harness.SendAsync("GET", "/nowhere");

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(response)));
    }

    [TestMethod]
    public async Task RunAsync_ConnectionFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoClient.ConnectAsync(harness);

        client.Connection.FailNextRead(new IOException(FailureText));
        await client.Serving.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(client.Connection.WrittenBytes), "A failed connection's text reached the client.");
    }

    [TestMethod]
    public async Task Post_BodyPastTheMessageLimit_SendsNoPlantedValue()
    {
        var harness = new SocketIoServerHarness();
        var client = await SocketIoPollingClient.OpenAsync(harness);
        var limits = new ExchangeLimits(TimeSpan.FromSeconds(30), 102400, 8192, maxMessageBytes: 10, 104857600);

        var response = await harness.SendRawAsync(
            $"POST {client.Target} HTTP/1.1\r\nHost: h\r\nContent-Length: 11\r\n\r\n42[\"hello\"]",
            harness.Context(limits));

        Assert.StartsWith("HTTP/1.1 413 Content Too Large\r\n", response);
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(Encoding.UTF8.GetBytes(response)));
    }
}
