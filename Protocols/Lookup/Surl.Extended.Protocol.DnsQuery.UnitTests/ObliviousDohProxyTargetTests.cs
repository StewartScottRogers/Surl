using System.Text;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>The <c>targethost</c> and <c>targetpath</c> variables of the proxy's URI template (RFC 9230 section 4.1; ADR-0222 decision 4).</summary>
[TestClass]
public sealed class ObliviousDohProxyTargetTests
{
    [TestMethod]
    [DataRow("targethost=t.test&targetpath=%2Fdns-query", "t.test", 443, "/dns-query", "t.test")]
    [DataRow("targetpath=%2Fq%3Fa%3D1&targethost=t.test%3A8443", "t.test", 8443, "/q?a=1", "t.test:8443")]
    [DataRow("targethost=127.0.0.1:9&targetpath=/x", "127.0.0.1", 9, "/x", "127.0.0.1:9")]
    [DataRow("targethost=%5B%3A%3A1%5D&targetpath=/x", "::1", 443, "/x", "[::1]")]
    [DataRow("targethost=[::1]:8080&targetpath=/x&other=1&&flag", "::1", 8080, "/x", "[::1]:8080")]
    [DataRow("targethost=a_b-c.test:65535&targetpath=/x", "a_b-c.test", 65535, "/x", "a_b-c.test:65535")]
    public void TryRead_AValidQuery_NamesTheTarget(string query, string host, int port, string path, string hostField)
    {
        Assert.IsTrue(ObliviousDohProxyTarget.TryRead(query, out var target));

        Assert.AreEqual(new ObliviousDohProxyTarget(host, port, path), target);
        Assert.AreEqual(hostField, target.HostField);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("targetpath=/x")]
    [DataRow("targethost=t.test")]
    [DataRow("targethost=t.test&targethost=u.test&targetpath=/x")]
    [DataRow("targethost=t.test&targetpath=/x&targetpath=/y")]
    [DataRow("targethost=&targetpath=/x")]
    [DataRow("targethost&targetpath=/x")]
    [DataRow("targethost=t.test&targetpath=")]
    [DataRow("targethost=t.test&targetpath=dns-query")]
    [DataRow("targethost=t.test&targetpath=/a%20b")]
    [DataRow("targethost=t.test&targetpath=/a%0D%0Ab")]
    [DataRow("targethost=t.test&targetpath=/a%7F")]
    [DataRow("targethost=t.test&targetpath=/%C3%A9")]
    [DataRow("targethost=t.test:0&targetpath=/x")]
    [DataRow("targethost=t.test:65536&targetpath=/x")]
    [DataRow("targethost=t.test:x&targetpath=/x")]
    [DataRow("targethost=t.test:&targetpath=/x")]
    [DataRow("targethost=t.test:-1&targetpath=/x")]
    [DataRow("targethost=a%0D%0Ab&targetpath=/x")]
    [DataRow("targethost=a/b&targetpath=/x")]
    [DataRow("targethost=u@t.test&targetpath=/x")]
    [DataRow("targethost=a%20b&targetpath=/x")]
    [DataRow("targethost=::1&targetpath=/x")]
    [DataRow("targethost=[::1&targetpath=/x")]
    [DataRow("targethost=[::1]x&targetpath=/x")]
    [DataRow("targethost=[::1]:&targetpath=/x")]
    [DataRow("targethost=[1.2.3.4]&targetpath=/x")]
    [DataRow("targethost=[t.test]&targetpath=/x")]
    [DataRow("targethost=[]&targetpath=/x")]
    public void TryRead_AQueryThatIsNotOneValidTarget_IsRefused(string query)
    {
        Assert.IsFalse(ObliviousDohProxyTarget.TryRead(query, out var target));

        Assert.IsNull(target);
    }

    [TestMethod]
    public void TryRead_ANullQuery_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ObliviousDohProxyTarget.TryRead(null!, out _));

    [TestMethod]
    public void HostField_APort443_IsLeftOut() =>
        Assert.AreEqual("t.test", new ObliviousDohProxyTarget("t.test", 443, "/x").HostField);

    [TestMethod]
    public void TryRead_ABracketedHostWithPort_KeepsTheWholeAuthorityOutOfTheHost() =>
        Assert.IsTrue(ObliviousDohProxyTarget.TryRead(Encoding.ASCII.GetString("targethost=[2001:db8::1]:444&targetpath=/x"u8), out var target) && target.Host == "2001:db8::1");
}
