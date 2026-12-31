using System.Net;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-3098: SurlServerOptions.HaproxyProtocol is --haproxy-protocol (ADR-0239 decision 1).
public sealed partial class SurlServerTests
{
    [TestMethod]
    public async Task StartAsync_HaproxyProtocol_TheEventsAndRecordCarryTheClaimedAddressAndWarns()
    {
        var connection = new FakeConnection([.. "PROXY TCP4 192.0.2.1 192.0.2.1 64601 18219\r\n"u8, .. CurlGetHello]);
        var seams = new ApiTestSeams(new FakeListenerFactory { ConnectionToAccept = connection });
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.Files["hello.txt"] = "hello"u8.ToArray();
        options.HaproxyProtocol = true;
        options.RecordExchanges = true;
        options.Log = new StringWriter();

        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var record = server.Exchanges.Single();

        Assert.AreEqual(IPEndPoint.Parse("192.0.2.1:64601"), record.Client);
        CollectionAssert.AreEqual(CurlGetHello, record.Received);
        StringAssert.StartsWith(Encoding.ASCII.GetString(record.Sent), "HTTP/1.1 200 OK\r\n");
        StringAssert.Contains(options.Log.ToString()!, "surl: warning: --haproxy-protocol: ");
    }

    [TestMethod]
    public void Options_HaproxyProtocol_IsOffByDefaultAndAddsItsWordWhenOn()
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0");

        Assert.IsFalse(options.HaproxyProtocol);
        CollectionAssert.DoesNotContain(SurlServerArguments.Compose(options).ToArray(), "--haproxy-protocol");

        options.HaproxyProtocol = true;

        CollectionAssert.Contains(SurlServerArguments.Compose(options).ToArray(), "--haproxy-protocol");
    }
}
