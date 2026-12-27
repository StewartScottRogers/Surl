using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Surl.Api;
using Surl.Protocol.Abstractions;

namespace Surl.Conformance;

/// <summary>
/// Two syslog senders that are not Surl's deliver to a <see cref="SurlServer"/> (ADR-0232 decision 11): util-linux
/// <c>logger</c> over UDP and TCP, and <c>rsyslogd</c> over TLS. Each is told to leave out the time and host, so the
/// message is fixed by RFC 5424's syntax alone: <c>&lt;131&gt;1 - - backup 42 DISK - disk full</c>, facility local0 (16)
/// and severity error (3). That, and its topic, are what a test expects; neither program's output is evidence of
/// anything else. Each program's version is written to the test's output. Inconclusive where a program is not
/// installed, never passed.
/// </summary>
[TestClass]
[TestCategory("Integration")]
public sealed class SyslogClientsSendToSurlTests
{
    private const string Message = "<131>1 - - backup 42 DISK - disk full";
    private const string Topic = "syslog/local0/error";

    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(60);

    // What makes logger write exactly Message.
    private static readonly string[] MessageArguments =
        ["--rfc5424=notime,notq,nohost", "-p", "local0.err", "-t", "backup", "--id=42", "--msgid", "DISK", "disk full"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    [DataRow(new[] { "--udp" }, DisplayName = "UDP")]
    [DataRow(new[] { "--tcp" }, DisplayName = "TCP, ended by a line feed")]
    [DataRow(new[] { "--tcp", "--octet-count" }, DisplayName = "TCP, counted")]
    public async Task Logger_SendsToSyslog_TheMessageIsOnTheBus(string[] carrier)
    {
        await RequireAsync("logger", "--version", "util-linux");
        await using var server = await StartAsync(new SurlServerOptions { AllowAnonymous = true }, "syslog");

        using var logger = Start(
            "logger", [.. carrier, "--server", "127.0.0.1", "--port", $"{server.BoundUrls[0].Port}", .. MessageArguments]);
        await ExitAsync(logger);

        await AssertOnTheBusAsync(server, logger);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    public async Task Rsyslogd_ForwardsOverTlsToAnAnonymousSyslogs_TheMessageIsOnTheBus()
    {
        await RequireAsync("logger", "--version", "util-linux");
        await RequireRsyslogOverTlsAsync();
        using var authority = TestCertificateAuthority.Create();
        await using var server = await StartAsync(
            new SurlServerOptions
            {
                AllowAnonymous = true,
                CertificateFile = authority.ServerCertificateFile,
                KeyFile = authority.ServerKeyFile,
            },
            "syslogs");

        await ForwardThroughRsyslogdAsync(server, authority);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Linux)]
    public async Task Rsyslogd_ForwardsOverTlsWithAClientCertificateSurlVerifies_TheMessageIsOnTheBus()
    {
        await RequireAsync("logger", "--version", "util-linux");
        await RequireRsyslogOverTlsAsync();
        using var authority = TestCertificateAuthority.Create();
        await using var server = await StartAsync(
            new SurlServerOptions
            {
                CertificateFile = authority.ServerCertificateFile,
                KeyFile = authority.ServerKeyFile,
                CaCertificateFile = authority.CaCertificateFile,
            },
            "syslogs");

        await ForwardThroughRsyslogdAsync(server, authority);
    }

    // rsyslogd runs as the test's user with every file of its own in a temporary folder: it takes one message from
    // logger on a socket there and forwards it, counted and unchanged, to the server over TLS. It always has a client
    // certificate to show; only a server started with a CA certificate asks for it.
    private async Task ForwardThroughRsyslogdAsync(SurlServer server, TestCertificateAuthority authority)
    {
        var folder = Directory.CreateTempSubdirectory("surl-rsyslogd-");
        try
        {
            var socket = Path.Combine(folder.FullName, "in.sock");
            var configuration = Path.Combine(folder.FullName, "rsyslog.conf");
            await File.WriteAllTextAsync(
                configuration,
                $$"""
                global(
                  workDirectory="{{folder.FullName}}"
                  DefaultNetstreamDriver="ossl"
                  DefaultNetstreamDriverCAFile="{{authority.CaCertificateFile}}"
                  DefaultNetstreamDriverCertFile="{{authority.ClientCertificateFile}}"
                  DefaultNetstreamDriverKeyFile="{{authority.ClientKeyFile}}"
                )
                module(load="imuxsock" SysSock.Use="off")
                input(type="imuxsock" Socket="{{socket}}")
                template(name="unchanged" type="string" string="%rawmsg%")
                action(type="omfwd" target="127.0.0.1" port="{{server.BoundUrls[0].Port}}" protocol="tcp"
                  StreamDriver="ossl" StreamDriverMode="1" StreamDriverAuthMode="x509/certvalid"
                  TCP_Framing="octet-counted" template="unchanged")

                """,
                TestContext.CancellationToken);
            using var rsyslogd = Start("rsyslogd", ["-n", "-f", configuration, "-i", Path.Combine(folder.FullName, "rsyslogd.pid")]);
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
                limit.CancelAfter(WaitLimit);
                while (!File.Exists(socket))
                {
                    Assert.IsFalse(rsyslogd.Process.HasExited, $"rsyslogd ended: {await rsyslogd.Error}");
                    await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
                }

                using var logger = Start("logger", ["--socket", socket, .. MessageArguments]);
                await ExitAsync(logger);
                await AssertOnTheBusAsync(server, logger);
            }
            finally
            {
                rsyslogd.Process.Kill();
                await rsyslogd.Process.WaitForExitAsync(CancellationToken.None);
                TestContext.WriteLine($"rsyslogd stderr: {await rsyslogd.Error}");
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private Task<SurlServer> StartAsync(SurlServerOptions options, string scheme)
    {
        options.AreExtensionsTurnedOn = true;
        options.RecordExchanges = true;
        options.ListenUrls.Add($"{scheme}://127.0.0.1:0");
        return SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private async Task AssertOnTheBusAsync(SurlServer server, RunningProgram sender)
    {
        await server.WaitForEventAsync(
            new SurlEventQuery { Kind = SurlEventKind.StoreChanged, Name = Topic }, WaitLimit, TestContext.CancellationToken);
        var log = await server.Messages.ReadLogAsync(Topic, cancellationToken: TestContext.CancellationToken);

        Assert.HasCount(1, log.Records, await sender.Error);
        Assert.AreEqual(Message, Encoding.UTF8.GetString(log.Records[0].Payload.Span));
    }

    // rsyslogd loads its TLS driver from a module that is a package of its own (rsyslog-openssl).
    private async Task RequireRsyslogOverTlsAsync()
    {
        await RequireAsync("rsyslogd", "-v", "rsyslogd");
        var found = new[] { "/usr/lib", "/usr/lib64" }.Where(Directory.Exists)
            .SelectMany(library => Directory.EnumerateFiles(
                library, "lmnsd_ossl.so", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2 }))
            .Any();
        if (!found)
        {
            Assert.Inconclusive("rsyslog's OpenSSL driver (rsyslog-openssl) is not installed.");
        }
    }

    // Inconclusive unless the program runs and names itself as the one meant (BSD's logger is another program).
    private async Task RequireAsync(string program, string versionOption, string namedAs)
    {
        var version = string.Empty;
        try
        {
            using var asked = Start(program, [versionOption]);
            version = await asked.Output;
        }
        catch (Win32Exception)
        {
            Assert.Inconclusive($"{program} is not installed.");
        }

        if (!version.Contains(namedAs, StringComparison.Ordinal))
        {
            Assert.Inconclusive($"{program} here is not {namedAs}'s.");
        }

        TestContext.WriteLine(version.Split('\n')[0]);
    }

    private async Task ExitAsync(RunningProgram program)
    {
        await program.Process.WaitForExitAsync(TestContext.CancellationToken);
        Assert.AreEqual(0, program.Process.ExitCode, await program.Error);
    }

    private RunningProgram Start(string program, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var process = Process.Start(start)!;
        return new RunningProgram(
            process,
            process.StandardOutput.ReadToEndAsync(TestContext.CancellationToken),
            process.StandardError.ReadToEndAsync(TestContext.CancellationToken));
    }

    private sealed record RunningProgram(Process Process, Task<string> Output, Task<string> Error) : IDisposable
    {
        public void Dispose() => Process.Dispose();
    }
}
