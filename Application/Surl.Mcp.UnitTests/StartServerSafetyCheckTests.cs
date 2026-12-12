using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Mcp;

[TestClass]
public sealed class StartServerSafetyCheckTests
{
    [TestMethod]
    [DataRow("localhost")]
    [DataRow("LocalHost")]
    [DataRow("127.0.0.1")]
    [DataRow("127.8.9.10")]
    [DataRow("::1")]
    public void IsLoopback_ALoopbackHost_IsTrue(string host) =>
        Assert.IsTrue(StartServerSafetyCheck.IsLoopback(host));

    [TestMethod]
    [DataRow("0.0.0.0")]
    [DataRow("::")]
    [DataRow("10.0.0.1")]
    [DataRow("localhost.example.com")]
    public void IsLoopback_AnyOtherHost_IsFalse(string host) =>
        Assert.IsFalse(StartServerSafetyCheck.IsLoopback(host));

    [TestMethod]
    [DataRow("localhost")]
    [DataRow("localhost:8080")]
    [DataRow("127.0.0.1:8080")]
    [DataRow("127.0.0.0/8")]
    [DataRow("127.1.0.0/16:80")]
    [DataRow("::1")]
    [DataRow("[::1]:8000-8100")]
    [DataRow("[::1/128]:80")]
    [DataRow("[::1]")]
    public void IsLoopbackDestination_ALoopbackDestination_IsTrue(string destination) =>
        Assert.IsTrue(StartServerSafetyCheck.IsLoopbackDestination(destination));

    [TestMethod]
    [DataRow("*")]
    [DataRow("db.test:5432")]
    [DataRow("10.1.0.0/16:443")]
    [DataRow("127.0.0.0/7")]
    [DataRow("127.0.0.0/x")]
    [DataRow("::1/64")]
    [DataRow("[::1/64]:80")]
    [DataRow("[::2]:80")]
    [DataRow("[::1")]
    public void IsLoopbackDestination_AnyOtherDestination_IsFalse(string destination) =>
        Assert.IsFalse(StartServerSafetyCheck.IsLoopbackDestination(destination));

    [TestMethod]
    public void FindRefusal_ANonLoopbackForwardingDestination_IsRefusedUnlessTheHostAllowsIt()
    {
        string[] words = ["sftp://127.0.0.1:0", "--allow-tcp-forwarding", "--tcp-forwarding-destination", "db.test:5432"];

        var refused = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null)).FindRefusal(words);
        var allowed = new StartServerSafetyCheck(new SurlMcpHostSettings { AllowNonLoopback = true }, new PathConfinement(null)).FindRefusal(words);

        Assert.AreEqual(
            "the forwarding destination db.test:5432 is not loopback; only whoever starts surl-mcp can allow it, with --allow-non-loopback",
            refused);
        Assert.IsNull(allowed);
    }

    [TestMethod]
    [DataRow("*")]
    [DataRow("10.0.0.0/8")]
    [DataRow("127.0.0.0/7")]
    public void FindRefusal_AMasqueProxyOriginBeyondLoopback_IsRefusedUnlessTheHostAllowsIt(string origin)
    {
        string[] words = ["masque://127.0.0.1:0/", "--self-signed", "--proxy-allow-origin", origin];

        var refused = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null)).FindRefusal(words);
        var allowed = new StartServerSafetyCheck(new SurlMcpHostSettings { AllowNonLoopback = true }, new PathConfinement(null)).FindRefusal(words);

        StringAssert.EndsWith(
            refused, " is not loopback; only whoever starts surl-mcp can allow it, with --allow-non-loopback");
        StringAssert.StartsWith(refused, "the proxy origin ");
        Assert.IsNull(allowed);
    }

    [TestMethod]
    public void FindRefusal_AMasqueProxyOriginInsideLoopback_IsAccepted()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.IsNull(check.FindRefusal(
            ["masque://127.0.0.1:0/", "--self-signed", "--proxy-allow-origin", "127.0.0.0/8", "--proxy-allow-origin", "::1/128"]));
    }

    [TestMethod]
    public void FindRefusal_LoopbackForwarding_IsAccepted()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.IsNull(check.FindRefusal(
            ["sftp://127.0.0.1:0", "--allow-tcp-forwarding", "--tcp-forwarding-destination", "127.0.0.1:8080"]));
    }

    [TestMethod]
    public void IsLocal_AUnixSocketListenUrlOnAnyHost_IsTrue() =>
        Assert.IsTrue(StartServerSafetyCheck.IsLocal(
            new ListenUrl("http", "example.com", 80) { UnixSocket = new UnixSocketAddress("/run/surl.sock", isAbstract: false) }));

    [TestMethod]
    public void FindListenHostRefusal_ANonLoopbackProxyListenUrl_IsRefused()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));
        var commandLine = new SurlCommandLine
        {
            ListenUrls = [new ListenUrl("http", "127.0.0.1", 0)],
            ProxyListenUrls = [new ListenUrl("http", "0.0.0.0", 3128) { IsProxy = true }],
        };

        Assert.AreEqual(
            "the listen host 0.0.0.0 is not loopback; only whoever starts surl-mcp can allow it, with --allow-non-loopback",
            check.FindListenHostRefusal(commandLine));
    }

    [TestMethod]
    public void FindListenHostRefusal_ALoopbackProxyListenUrl_IsAccepted()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));
        var commandLine = new SurlCommandLine { ProxyListenUrls = [new ListenUrl("https", "::1", 3129) { IsProxy = true }] };

        Assert.IsNull(check.FindListenHostRefusal(commandLine));
    }

    [TestMethod]
    public void FindListenHostRefusal_ANonLoopbackProxyListenUrlTheHostAllows_IsAccepted()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings { AllowNonLoopback = true }, new PathConfinement(null));
        var commandLine = new SurlCommandLine { ProxyListenUrls = [new ListenUrl("http", "192.0.2.1", 3128) { IsProxy = true }] };

        Assert.IsNull(check.FindListenHostRefusal(commandLine));
    }

    [TestMethod]
    [DataRow("--config=surl.conf")]
    [DataRow("-Ksurl.conf")]
    public void FindRefusal_AConfigFileSpelledAttached_IsRefused(string word)
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.AreEqual(StartServerSafetyCheck.ConfigFileRule, check.FindRefusal(["http://127.0.0.1:0", word]));
    }

    [TestMethod]
    [DataRow("-sKsurl.conf")]
    [DataRow("-vKsurl.conf")]
    public void FindRefusal_AConfigFileInAShortBundle_IsRefused(string word)
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.AreEqual(StartServerSafetyCheck.ConfigFileRule, check.FindRefusal(["http://127.0.0.1:0", word]));
    }

    [TestMethod]
    [DataRow("-Ksurl.conf")]
    [DataRow("--config")]
    [DataRow("--config=surl.conf")]
    public void FindRefusal_AConfigFileAfterAWordSurlRefuses_IsStillRefused(string word)
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.AreEqual(
            StartServerSafetyCheck.ConfigFileRule,
            check.FindRefusal(["http://127.0.0.1:0", "--no-such-option", word]));
    }

    [TestMethod]
    [DataRow("-uK:secret")]
    [DataRow("-vuK:secret")]
    public void FindRefusal_AShortBundleWhoseArgumentHoldsK_IsNotRefusedAsAConfigFile(string word)
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.IsNull(check.FindRefusal(["http://127.0.0.1:0", word]));
    }

    [TestMethod]
    public void FindRefusal_WordsSurlRefuses_AreLeftToSurlApi()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.IsNull(check.FindRefusal(["http://0.0.0.0:0", "--no-such-option"]));
    }

    [TestMethod]
    public void FindRefusal_AnExtendedSchemeOnANonLoopbackHost_IsRefused()
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));
        var scheme = Cli.ExtendedSchemeDefaultPorts.Schemes.First();

        Assert.IsNotNull(check.FindRefusal([$"{scheme}://0.0.0.0:0"]));
    }

    // BL-2840 (ADR-0217 decision 10): a pipe is local; a fixed name must be * or under surl-.
    [TestMethod]
    [DataRow("*")]
    [DataRow("surl-test")]
    [DataRow("SURL-Test")]
    [DataRow(@"\\.\pipe\surl-test")]
    public void FindRefusal_ANamedPipeStarOrUnderTheSurlPrefix_IsAccepted(string name)
    {
        var check = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null));

        Assert.IsNull(check.FindRefusal(["http://localhost/", "--named-pipe", name]));
    }

    [TestMethod]
    [DataRow("docker_engine", "docker_engine")]
    [DataRow(@"\\.\pipe\docker_engine", "docker_engine")]
    [DataRow("surl", "surl")]
    public void FindRefusal_AFixedNamedPipeOutsideThePrefix_IsRefusedUnlessTheHostAllowsIt(string name, string shown)
    {
        string[] words = ["http://localhost/", "--named-pipe", name];

        var refused = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null)).FindRefusal(words);
        var allowed = new StartServerSafetyCheck(new SurlMcpHostSettings { AllowNonLoopback = true }, new PathConfinement(null)).FindRefusal(words);

        Assert.AreEqual(
            $"the pipe name {shown} is not * or under surl-; only whoever starts surl-mcp can allow it, with --allow-non-loopback",
            refused);
        Assert.IsNull(allowed);
    }

    // BL-2847 (ADR-0218 decision 7): only an endpoint that reaches this partition is local, whatever the listen URL's host.
    [TestMethod]
    [DataRow("vsock:local:5000", true)]
    [DataRow("hyperv:loopback:2761", true)]
    [DataRow("vsock:host:5000", false)]
    [DataRow("vsock:any:*", false)]
    [DataRow("vsock:7:5000", false)]
    [DataRow("hyperv:children:2761", false)]
    [DataRow("hyperv:parent:2761", false)]
    [DataRow("hyperv:any:2761", false)]
    [DataRow("hyperv:11111111-2222-3333-4444-555555555555:2761", false)]
    public void FindRefusal_AVmSocket_IsAcceptedOnlyWhenItReachesThisPartitionUnlessTheHostAllowsIt(string endpoint, bool isLocal)
    {
        string[] words = ["http://localhost/", "--vm-socket", endpoint];

        var refused = new StartServerSafetyCheck(new SurlMcpHostSettings(), new PathConfinement(null)).FindRefusal(words);
        var allowed = new StartServerSafetyCheck(new SurlMcpHostSettings { AllowNonLoopback = true }, new PathConfinement(null)).FindRefusal(words);

        Assert.AreEqual(isLocal, refused is null);
        Assert.IsNull(allowed);
        if (!isLocal)
        {
            StringAssert.EndsWith(refused, "reaches other partitions, not only this one; only whoever starts surl-mcp can allow it, with --allow-non-loopback");
        }
    }

    [TestMethod]
    public void IsLocal_AVmSocketListenUrlOnALoopbackHost_IsFalseUnlessItReachesOnlyThisPartition()
    {
        Assert.IsFalse(StartServerSafetyCheck.IsLocal(
            new ListenUrl("http", "localhost", 80) { VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.HostCid, 5) }));
        Assert.IsTrue(StartServerSafetyCheck.IsLocal(
            new ListenUrl("http", "example.com", 80) { VmSocket = VmSocketAddress.ForVsock(VmSocketAddress.LocalCid, 5) }));
    }

    [TestMethod]
    public void IsLocal_ANamedPipeListenUrlOnAnyHost_IsTrue() =>
        Assert.IsTrue(StartServerSafetyCheck.IsLocal(
            new ListenUrl("http", "example.com", 80) { NamedPipe = new NamedPipeAddress("surl-test") }));
}
