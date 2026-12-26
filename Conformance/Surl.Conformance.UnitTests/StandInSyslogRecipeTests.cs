using System.Net.Sockets;
using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Recipe: a test uses a <see cref="SurlServer"/> as the log collector behind a program that logs over
/// <c>syslog</c> (BL-3027), and reads what it logged from the message bus. The program here is a
/// <see cref="UdpClient"/> sending the shared syslog specification's case S2; upstream curl speaks no syslog.
/// The same code is on the wiki page <c>Syslog-As-A-Stand-In.md</c>.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class StandInSyslogRecipeTests
{
    private const string Logged = "<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ProgramLogsOverSyslog_TheTestReadsTheMessageFromTheBus()
    {
        var options = new SurlServerOptions { AllowAnonymous = true, AreExtensionsTurnedOn = true, RecordExchanges = true };
        options.ListenUrls.Add("syslog://127.0.0.1:0");
        await using var server = await SurlServer.StartAsync(options, TestContext.CancellationToken);

        using (var program = new UdpClient())
        {
            await program.SendAsync(Encoding.ASCII.GetBytes(Logged), "127.0.0.1", server.BoundUrls[0].Port, TestContext.CancellationToken);
        }

        await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.StoreChanged, Name = "syslog/local0/error" },
            TimeSpan.FromSeconds(30),
            TestContext.CancellationToken);
        var log = await server.Messages.ReadLogAsync("syslog/local0/error", cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(Logged, Encoding.UTF8.GetString(log.Records.Single().Payload.Span));
    }
}
