using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// <c>--vm-socket</c> read into <see cref="SurlCommandLine.VmSocket"/> and the one listen URL's
/// <see cref="ListenUrl.VmSocket"/>, and its refusals (ADR-0218, decisions 1 and 2). Every test here
/// passes on every platform: the option is read everywhere, and only binding it is platform-specific.
/// </summary>
[TestClass]
public sealed class CommandLineParserVmSocketTests
{
    private const string Url = "http://localhost/";

    [TestMethod]
    public void Parse_NoVmSocket_ListensOnTcp()
    {
        var commandLine = Served(Url);

        Assert.IsNull(commandLine.VmSocket);
        Assert.IsNull(commandLine.ListenUrls[0].VmSocket);
    }

    [TestMethod]
    public void Parse_VmSocket_SetsTheEndpointOnTheListenUrl()
    {
        var commandLine = Served("--vm-socket", "vsock:local:5000", Url);

        var expected = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5000);
        Assert.AreEqual(expected, commandLine.VmSocket);
        Assert.AreEqual(new ListenUrl("http", "localhost", 80) { VmSocket = expected }, commandLine.ListenUrls.Single());
    }

    [TestMethod]
    public void Parse_VmSocketAfterTheListenUrl_SetsItAsWell() =>
        Assert.AreEqual(VmSocketAddress.ForVsock(VmSocketAddress.HostCid, VmSocketAddress.AnyPort), Served(Url, "--vm-socket=VSOCK:Host:*").ListenUrls[0].VmSocket);

    [TestMethod]
    public void Parse_HyperVWithAPort_ReadsTheTemplateService() =>
        Assert.AreEqual(
            VmSocketAddress.ForHyperV(VmSocketAddress.ChildrenVmId, new Guid("00000ac9-facb-11e6-bd58-64006a7986d3")),
            Served("--vm-socket", "hyperv:children:2761", Url).VmSocket);

    [TestMethod]
    public void Parse_VmSocketGivenTwice_TheLastWins() =>
        Assert.AreEqual(VmSocketAddress.ForVsock(7, 8), Served("--vm-socket", "vsock:1:1", "--vm-socket", "vsock:7:8", Url).VmSocket);

    [TestMethod]
    public void Parse_VmSocketWithoutItsArgument_IsRefused() =>
        AssertRefused([Url, "--vm-socket"], $"option --vm-socket: {CommandLineParser.RequiresParameter}");

    [TestMethod]
    [DataRow("", "the endpoint is empty")]
    [DataRow("tcp:1:2", "the family 'tcp' is neither hyperv nor vsock")]
    [DataRow("vsock:1:2:3", "the endpoint has more than three parts; write <family>:<first>:<second>")]
    [DataRow("vsock:1", "the endpoint is missing a part; write <family>:<first>:<second>")]
    [DataRow("vsock:0:5", "the context id cannot be 0, the hypervisor")]
    [DataRow("vsock:x:5", "the context id 'x' is not local, host, any or a decimal number from 1 to 4294967295")]
    [DataRow("vsock:1:x", "the port 'x' is neither * nor a decimal number from 0 to 4294967295")]
    [DataRow("hyperv:nobody:5", "the VM 'nobody' is not a GUID, children, parent, loopback or any")]
    [DataRow("hyperv:any:*", "the service cannot be '*': a Hyper-V service id must be registered first")]
    [DataRow("hyperv:any:x", "the service 'x' is neither a GUID nor a decimal port from 0 to 4294967295")]
    public void Parse_VmSocketWithAnInvalidEndpoint_IsRefusedWithTheAddressReason(string argument, string reason) =>
        AssertRefused(["--vm-socket", argument, Url], $"option --vm-socket: {reason}");

    [TestMethod]
    public void Parse_VmSocketWithTwoListenUrls_IsRefused() =>
        AssertRefused(["--vm-socket", "vsock:1:1", Url, "https://localhost/"], "option --vm-socket: serves one listen URL, and 2 were given");

    [TestMethod]
    [DataRow("tftp")]
    [DataRow("coap")]
    [DataRow("coaps")]
    [DataRow("dns")]
    public void Parse_VmSocketWithAUdpScheme_IsRefusedAsUdp(string scheme)
    {
        var failure = Refused(["--vm-socket", "vsock:1:1", $"{scheme}://localhost/"], [scheme]);

        Assert.AreEqual($"option --vm-socket: {scheme} listens on UDP", failure.Message);
    }

    [TestMethod]
    public void Parse_VmSocketWithHttp3_IsRefusedAsUdp() =>
        AssertRefused(["--http3", "--vm-socket", "vsock:1:1", "https://localhost/"], "option --vm-socket: --http3 listens on UDP");

    [TestMethod]
    public void Parse_VmSocketWithAProxyListenUrl_IsRefusedAsAProxy() =>
        AssertRefused(["--vm-socket", "vsock:1:1", "-x", "socks5h://localhost"], "option --vm-socket: cannot be used with --proxy");

    [TestMethod]
    [DataRow("--unix-socket", "a.sock", "--unix-socket")]
    [DataRow("--abstract-unix-socket", "a", "--abstract-unix-socket")]
    [DataRow("--named-pipe", "p", "--named-pipe")]
    public void Parse_VmSocketWithAnotherEndpoint_IsRefusedInEitherOrder(string option, string argument, string named)
    {
        AssertRefused(["--vm-socket", "vsock:1:1", option, argument, Url], $"option --vm-socket: cannot be used with {named}");
        AssertRefused([option, argument, "--vm-socket", "vsock:1:1", Url], $"option --vm-socket: cannot be used with {named}");
    }

    [TestMethod]
    public void Parse_VmSocketWithANamedPipeAndAUnixSocket_NamesTheNamedPipe() =>
        AssertRefused(
            ["--vm-socket", "vsock:1:1", "--named-pipe", "p", "--unix-socket", "a.sock", Url],
            "option --vm-socket: cannot be used with --named-pipe");

    [TestMethod]
    public void Parse_VmSocketWithNoListenUrl_IsRefusedForTheMissingUrl() =>
        Assert.AreEqual(CommandLineParser.NoUrlSpecified, Refused(["--vm-socket", "vsock:1:1"], []).Message);

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        return result.CommandLine!;
    }

    private static CommandLineFailure Refused(string[] arguments, string[] extendedSchemes)
    {
        var result = CommandLineParser.Parse(arguments, extendedSchemes);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.IsTrue(result.Failure.FollowedByTryHelpLine);
        return result.Failure;
    }

    private static void AssertRefused(string[] arguments, string message) =>
        Assert.AreEqual(message, Refused(arguments, []).Message);
}
