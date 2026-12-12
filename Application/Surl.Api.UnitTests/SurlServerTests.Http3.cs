using System.Threading.Channels;
using Surl.Http3;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2894: the QUIC and HTTP/3 test client Surl.Http3.TestClient.UnitTests shares speaks to a server Surl.Api started,
// over the datagram flow FakeListenerFactory hands its datagram listener, so no test opens a socket or a UDP port.
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task StartAsync_Http3_AnswersAGetOverAQuicHandshakeOnAFakeDatagramFlow()
    {
        using var client = new Http3TestQuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new ApiTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var options = ApiTestSeams.Options("https://127.0.0.1:0");
        options.SelfSigned = true;
        options.AdditionalArguments.Add("--http3");
        options.Files["hello.txt"] = "hello"u8.ToArray();
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(ExchangeTimeLimit);

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await client.OpenAsync(patience.Token);
        client.Send(0, client.Request("GET", "/hello.txt"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), patience.Token);
        var response = client.Response(0);

        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("hello", response.BodyText);
        Assert.IsTrue(response.Fin);
    }
}
