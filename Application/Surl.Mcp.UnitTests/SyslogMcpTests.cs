using System.Text;
using Surl.Api;

namespace Surl.Mcp;

// BL-3026, ADR-0232: start_server serves syslog, and read_log shows what a sender sent. The message is the shared syslog
// specification's case S2, ended by a line feed, with no socket opened.
[TestClass]
public sealed class SyslogMcpTests
{
    private const string S2 = "<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task StartServer_Syslog_ReadLogShowsTheMessageSent()
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(S2 + "\n"));
        await using var host = new McpTestHost(
            listenerFactory: new FakeListenerFactory { ConnectionToAccept = connection }, areExtensionsTurnedOn: true);

        var started = await McpTestHost.CallAsync(
            host.StartServer, """{"listen_urls": ["syslog://127.0.0.1:0"], "arguments": ["--allow-anonymous"]}""", TestContext.CancellationToken);
        await connection.Disposed.WaitAsync(TimeSpan.FromSeconds(30), TestContext.CancellationToken);
        var log = await McpTestHost.CallAsync(
            host.ReadLog, """{"server_id": "s1", "topic": "syslog/local0/error"}""", TestContext.CancellationToken);

        Assert.IsFalse(started.IsError, started.TextContent.FirstOrDefault());
        Assert.IsFalse(log.IsError, log.TextContent.FirstOrDefault());
        StringAssert.Contains(log.StructuredContent!.Value.GetRawText(), "2026-12-25T10:00:00Z web1 backup 42 DISK - disk full");
    }
}
