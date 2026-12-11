using System.Net;

namespace Surl.Protocol.Ssh;

/// <summary>
/// Which destinations a <c>direct-tcpip</c> channel may name (ADR-0051 Amendment 3 decisions 2 and 3):
/// loopback alone, the grammar of a listed destination, and what each form admits.
/// </summary>
[TestClass]
public sealed class SshForwardingRuleTests
{
    [TestMethod]
    [DataRow("127.0.0.1", 8080u)]
    [DataRow("127.5.5.5", 1u)]
    [DataRow("::1", 80u)]
    [DataRow("[::1]", 80u)]
    [DataRow("localhost", 65535u)]
    [DataRow("LocalHost", 22u)]
    [DataRow("::ffff:127.0.0.1", 80u)]
    public void Admits_LoopbackOnly_AdmitsLoopbackOnAnyPort(string host, uint port)
    {
        Assert.IsTrue(SshForwardingRule.LoopbackOnly.Admits(host, port));
    }

    [TestMethod]
    [DataRow("10.0.0.1", 80u)]
    [DataRow("example.test", 80u)]
    [DataRow("::2", 80u)]
    [DataRow("127.0.0.1", 0u)]
    [DataRow("127.0.0.1", 65536u)]
    [DataRow("fe80::1%eth0", 80u)]
    public void Admits_LoopbackOnly_RefusesEverythingElseAndPortsOutsideTheRange(string host, uint port)
    {
        Assert.IsFalse(SshForwardingRule.LoopbackOnly.Admits(host, port));
    }

    [TestMethod]
    public void LoopbackOnly_ListsNothingAndAdmitsNotEverything()
    {
        Assert.IsFalse(SshForwardingRule.LoopbackOnly.AdmitsEveryDestination);
        Assert.IsEmpty(SshForwardingRule.LoopbackOnly.ListedAddressRanges);
    }

    [TestMethod]
    public void TryWithDestination_Star_AdmitsEveryHostAndPort()
    {
        var rule = Widen(SshForwardingRule.LoopbackOnly, "*");

        Assert.IsTrue(rule.AdmitsEveryDestination);
        Assert.IsTrue(rule.Admits("anything.test", 9));
        Assert.IsFalse(rule.Admits("anything.test", 0));
        Assert.IsEmpty(rule.ListedAddressRanges);
    }

    [TestMethod]
    [DataRow("127.0.0.1:8080", "127.0.0.1", 8080u, true)]
    [DataRow("db.test:5432", "db.test", 5432u, true)]
    [DataRow("db.test:5432", "DB.Test", 5432u, true)]
    [DataRow("db.test:5432", "db.test", 5433u, false)]
    [DataRow("db.test:5432", "other.db.test", 5432u, false)]
    [DataRow("db.test", "db.test", 1u, true)]
    [DataRow("db.test:*", "db.test", 65535u, true)]
    [DataRow("10.1.0.0/16:443", "10.1.200.9", 443u, true)]
    [DataRow("10.1.0.0/16:443", "10.2.0.1", 443u, false)]
    [DataRow("10.1.0.0/16:443", "10.1.0.1", 80u, false)]
    [DataRow("10.1.0.0/16", "10.1.0.1", 80u, true)]
    [DataRow("172.16.0.0/12", "172.31.1.1", 80u, true)]
    [DataRow("172.16.0.0/12", "172.32.0.1", 80u, false)]
    [DataRow("0.0.0.0/0", "8.8.8.8", 80u, true)]
    [DataRow("10.0.0.0/8", "fd00::1", 80u, false)]
    [DataRow("10.0.0.7", "10.0.0.7", 80u, true)]
    [DataRow("10.0.0.7", "10.0.0.8", 80u, false)]
    [DataRow("[::1]:8000-8100", "::1", 8050u, true)]
    [DataRow("[fd00::1]:8000-8100", "fd00::1", 8050u, true)]
    [DataRow("[fd00::1]:8000-8100", "fd00::1", 8101u, false)]
    [DataRow("[fd00::1]:8000-8100", "fd00::1", 7999u, false)]
    [DataRow("[fd00::/8]:80", "fd12::5", 80u, true)]
    [DataRow("[fd00::/8]", "fe00::5", 80u, false)]
    [DataRow("fd00::/8", "fd12::5", 9u, true)]
    [DataRow("fd00::1", "fd00::1", 9u, true)]
    [DataRow("10.0.0.7", "db.test", 80u, false)]
    [DataRow("db.test", "10.0.0.7", 80u, false)]
    [DataRow("host-1_a.test", "host-1_a.test", 80u, true)]
    public void TryWithDestination_ADestination_AdmitsWhatItNames(string destination, string host, uint port, bool admitted)
    {
        var rule = Widen(SshForwardingRule.LoopbackOnly, destination);

        Assert.AreEqual(admitted, rule.Admits(host, port));
        Assert.IsFalse(rule.AdmitsEveryDestination);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("[")]
    [DataRow("[]")]
    [DataRow("[::1")]
    [DataRow("[::1]x")]
    [DataRow("[::1]:")]
    [DataRow(":80")]
    [DataRow("host:")]
    [DataRow("host:0")]
    [DataRow("host:65536")]
    [DataRow("host:9-1")]
    [DataRow("host:a")]
    [DataRow("host:1-2-3")]
    [DataRow("host:80:90")]
    [DataRow("a b")]
    [DataRow(".host")]
    [DataRow("host.")]
    [DataRow("-host")]
    [DataRow("host-")]
    [DataRow("1.2.3.4.5")]
    [DataRow("256.1.1.1")]
    [DataRow("10.0.0.0/33")]
    [DataRow("fd00::/129")]
    [DataRow("10.0.0.0/x")]
    [DataRow("x/8")]
    [DataRow("host/8")]
    [DataRow("fe80::1%eth0")]
    [DataRow("*.example.test")]
    public void TryWithDestination_NotADestination_IsRefused(string destination)
    {
        var read = SshForwardingRule.LoopbackOnly.TryWithDestination(destination, out var rule);

        Assert.IsFalse(read);
        Assert.IsNull(rule);
    }

    [TestMethod]
    public void TryWithDestination_Several_WidensEachInTurnAndNamesTheAddressRangesListed()
    {
        var first = Widen(SshForwardingRule.LoopbackOnly, "10.1.0.0/16:443");
        var second = Widen(first, "db.test:5432");
        var third = Widen(second, "[fd00::7]:80");

        Assert.IsTrue(third.Admits("10.1.2.3", 443));
        Assert.IsTrue(third.Admits("db.test", 5432));
        Assert.IsTrue(third.Admits("fd00::7", 80));
        Assert.IsFalse(first.Admits("db.test", 5432), "A rule is immutable: the one widened is unchanged.");
        CollectionAssert.AreEqual(
            new[] { (IPAddress.Parse("10.1.0.0"), 16), (IPAddress.Parse("fd00::7"), 128) },
            third.ListedAddressRanges.ToArray());
    }

    private static SshForwardingRule Widen(SshForwardingRule rule, string destination)
    {
        Assert.IsTrue(rule.TryWithDestination(destination, out var widened), destination);

        return widened!;
    }

    [TestMethod]
    public void TryWithDestination_NullDestination_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SshForwardingRule.LoopbackOnly.TryWithDestination(null!, out _));
    }

    [TestMethod]
    public void Admits_NullHost_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SshForwardingRule.LoopbackOnly.Admits(null!, 80));
    }
}
