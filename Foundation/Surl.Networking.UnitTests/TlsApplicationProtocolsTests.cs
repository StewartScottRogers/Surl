using Surl.Protocol.Abstractions;

namespace Surl.Networking;

[TestClass]
public sealed class TlsApplicationProtocolsTests
{
    [TestMethod]
    [DataRow("https", "h2,http/1.1")]
    [DataRow("wss", "http/1.1")]
    [DataRow("s3", "http/1.1")]
    [DataRow("oci", "http/1.1")]
    [DataRow("mcps", "http/1.1")]
    [DataRow("az", "http/1.1")]
    [DataRow("gs", "http/1.1")]
    [DataRow("abfss", "http/1.1")]
    [DataRow("grpcs", "h2,http/1.1")]
    [DataRow("abfs", "")]
    [DataRow("ftp", "")]
    [DataRow("ftps", "")]
    [DataRow("imaps", "")]
    [DataRow("http", "")]
    public void ForScheme_OffersH2ThenHttp11ForHttpsAndHttp11OnlyForWssAndS3(string scheme, string expected) =>
        Assert.AreEqual(expected, string.Join(",", TlsApplicationProtocols.ForScheme(scheme)));

    [TestMethod]
    [DataRow("xmpps", "xmpp-client")]
    [DataRow("ws", "")]
    [DataRow("s4", "")]
    [DataRow("ocj", "")]
    [DataRow("mcpx", "")]
    [DataRow("ax", "")]
    [DataRow("abfsx", "")]
    [DataRow("gx", "")]
    [DataRow("grpcx", "")]
    [DataRow("xmppx", "")]
    [DataRow("httpx", "")]
    [DataRow("", "")]
    public void ForScheme_ListedSchemesAndSameLengthLookAlikes_OfferTheirOwnListOrNone(string scheme, string expected) =>
        Assert.AreEqual(expected, string.Join(",", TlsApplicationProtocols.ForScheme(scheme)));

    [TestMethod]
    [DataRow("https", true, "h2,http/1.1")]
    [DataRow("http", true, "")]
    [DataRow("https", false, "h2,http/1.1")]
    [DataRow("wss", false, "http/1.1")]
    [DataRow("grpcs", false, "h2,http/1.1")]
    [DataRow("grpcs", true, "h2,http/1.1")]
    [DataRow("xmpps", false, "xmpp-client")]
    [DataRow("ftps", false, "")]
    [DataRow("dns", false, "")]
    public void ForListener_OffersTheSchemesListForAProxyListenerToo(string scheme, bool isProxy, string expected) =>
        Assert.AreEqual(
            expected,
            string.Join(",", TlsApplicationProtocols.ForListener(new ListenUrl(scheme, "127.0.0.1", 0) { IsProxy = isProxy })));


    [TestMethod]
    [DataRow(true, true, "h2,http/1.1")]
    [DataRow(true, false, "dot")]
    [DataRow(false, true, "")]
    public void ForListener_DnsListenerOffersH2ThenHttp11ForDnsOverHttpsAndDotForDnsOverTls(bool isImplicitTls, bool isDnsOverHttps, string expected) =>
        Assert.AreEqual(
            expected,
            string.Join(",", TlsApplicationProtocols.ForListener(new ListenUrl("dns", "127.0.0.1", 443) { IsImplicitTls = isImplicitTls, IsDnsOverHttps = isDnsOverHttps })));
}
