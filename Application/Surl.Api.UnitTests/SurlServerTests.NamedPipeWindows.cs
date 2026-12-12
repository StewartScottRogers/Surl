using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2841: the real named pipe listener through Surl.Api, on Windows only (ADR-0217 decisions 5, 6, 8 and 10).
// A pipe on the local machine, made and removed by the test, is local IPC like a loopback socket: fast tests, not Integration.
public sealed partial class SurlServerTests
{
    private const string PipeNamespacePrefix = @"\\.\pipe\";

    private static string NewPipeNameForApi() => "surl-api-test-" + Guid.NewGuid().ToString("N");

    private static SurlServerOptions OptionsForPipe(string name)
    {
        var options = ApiTestSeams.Options("http://localhost/");
        options.NamedPipe = name;

        return options;
    }

    private async Task<string> GetStatusLineOverPipeAsync(string pipePath)
    {
        await using var client = new NamedPipeClientStream(".", pipePath[PipeNamespacePrefix.Length..], PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(10_000, TestContext.CancellationToken);
        var request = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n");
        await client.WriteAsync(request, TestContext.CancellationToken);
        var buffer = new byte[12];
        await client.ReadExactlyAsync(buffer, TestContext.CancellationToken);

        return Encoding.ASCII.GetString(buffer, 0, 9);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_AFixedPipeNameOnWindows_IsServedAtThatNameAndCleanedUpOnDispose()
    {
        var name = NewPipeNameForApi();
        var server = await SurlServer.StartAsync(OptionsForPipe(name), TestContext.CancellationToken);
        string statusLine;

        try
        {
            Assert.AreEqual(PipeNamespacePrefix + name, server.BoundNamedPipe);
            statusLine = await GetStatusLineOverPipeAsync(server.BoundNamedPipe!);
        }
        finally
        {
            await server.DisposeAsync();
        }

        Assert.AreEqual("HTTP/1.1 ", statusLine);
        await using var late = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Assert.ThrowsAsync<TimeoutException>(() => late.ConnectAsync(200, TestContext.CancellationToken));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_ANameAnotherServerHolds_FailsWithTheAddressInUseBindFailure()
    {
        var name = NewPipeNameForApi();
        await using var first = await SurlServer.StartAsync(OptionsForPipe(name), TestContext.CancellationToken);

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(OptionsForPipe(name), TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.BindFailed, refusal.ExitCode);
        Assert.AreEqual($@"(45) Could not bind \\.\pipe\{name}: the pipe exists already", refusal.Lines[0]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_ANameAnotherProgramsPipeHolds_FailsWithTheAddressInUseBindFailure()
    {
        var name = NewPipeNameForApi();
        await using var foreign = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        var refusal = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(OptionsForPipe(name), TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.BindFailed, refusal.ExitCode);
        Assert.AreEqual($@"(45) Could not bind \\.\pipe\{name}: the pipe exists already", refusal.Lines[0]);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public async Task StartAsync_TwentyChosenPipeNamesSideBySide_EachServerAnswersHttpOnItsOwnPipe()
    {
        var servers = new List<SurlServer>();

        try
        {
            for (var index = 0; index < 20; index++)
            {
                servers.Add(await SurlServer.StartAsync(OptionsForPipe("*"), TestContext.CancellationToken));
            }

            Assert.HasCount(20, servers.Select(server => server.BoundNamedPipe).Distinct());

            foreach (var server in servers)
            {
                Assert.AreEqual("HTTP/1.1 ", await GetStatusLineOverPipeAsync(server.BoundNamedPipe!));
            }
        }
        finally
        {
            foreach (var server in servers)
            {
                await server.DisposeAsync();
            }
        }
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [SupportedOSPlatform("windows")]
    public async Task StartAsync_ARealPipe_GrantsOnlyTheTokensOwnerAndNobodyElse()
    {
        await using var server = await SurlServer.StartAsync(OptionsForPipe("*"), TestContext.CancellationToken);
        var name = server.BoundNamedPipe![PipeNamespacePrefix.Length..];
        await using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(10_000, TestContext.CancellationToken);

        var rules = client.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));

        // ADR-0217 amendment 1: the token's owner (BUILTIN\Administrators when elevated), never Everyone or Anonymous.
        var tokensOwner = WindowsIdentity.GetCurrent().Owner;
        Assert.IsNotEmpty(rules);
        foreach (PipeAccessRule rule in rules)
        {
            Assert.AreEqual(tokensOwner, rule.IdentityReference, $"The pipe's access rule names {rule.IdentityReference}.");
            Assert.AreEqual(AccessControlType.Allow, rule.AccessControlType);
        }
    }
}
