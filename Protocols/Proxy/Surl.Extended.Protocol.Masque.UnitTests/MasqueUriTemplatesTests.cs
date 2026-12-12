namespace Surl.Extended.Protocol.Masque;

/// <summary>The URI templates of RFC 9298 section 2 and RFC 9484 section 3 and how ADR-0216 decision 3 classifies a path.</summary>
[TestClass]
public sealed class MasqueUriTemplatesTests
{
    [TestMethod]
    [DataRow("/.well-known/masque/udp/192.0.2.6/443/", "192.0.2.6", 443, "192.0.2.6:443", DisplayName = "RFC 9298 section 2's own example")]
    [DataRow("/.well-known/masque/udp/target.example.com/53/", "target.example.com", 53, "target.example.com:53", DisplayName = "A DNS name")]
    [DataRow("/.well-known/masque/udp/2001%3Adb8%3A%3A42/443/", "2001:db8::42", 443, "[2001:db8::42]:443", DisplayName = "An IPv6 literal, colons as %3A")]
    [DataRow("/.well-known/masque/udp/%31%32%37.0.0.1/5353/?q=1", "127.0.0.1", 5353, "127.0.0.1:5353", DisplayName = "A percent-escaped digit and a query ignored")]
    [DataRow("/.well-known/masque/udp/a_b-c.d/65535/", "a_b-c.d", 65535, "a_b-c.d:65535", DisplayName = "The highest port")]
    public void Classify_UdpPathOfTheTemplate_NamesTheTarget(string path, string host, int port, string text)
    {
        var classified = MasqueUriTemplates.Classify(path, string.Empty);

        Assert.AreEqual(MasquePathKind.UdpTarget, classified.Kind);
        Assert.AreEqual(host, classified.Host);
        Assert.AreEqual(port, classified.Port);
        Assert.AreEqual(text, classified.TargetText);
    }

    [TestMethod]
    [DataRow("/.well-known/masque/udp//443/", DisplayName = "Empty host")]
    [DataRow("/.well-known/masque/udp/host//", DisplayName = "Empty port")]
    [DataRow("/.well-known/masque/udp/host/0/", DisplayName = "Port 0")]
    [DataRow("/.well-known/masque/udp/host/65536/", DisplayName = "Port past 65535")]
    [DataRow("/.well-known/masque/udp/host/-1/", DisplayName = "Signed port")]
    [DataRow("/.well-known/masque/udp/host/http/", DisplayName = "Port not a number")]
    [DataRow("/.well-known/masque/udp/host/4%3/", DisplayName = "Escape cut short")]
    [DataRow("/.well-known/masque/udp/host/4%zz/", DisplayName = "Escape not hexadecimal")]
    [DataRow("/.well-known/masque/udp/%FF/443/", DisplayName = "Bytes that are not UTF-8")]
    [DataRow("/.well-known/masque/udp/hé/443/", DisplayName = "A character past ASCII")]
    [DataRow("/.well-known/masque/udp/a%2Fb/443/", DisplayName = "A slash in the host")]
    [DataRow("/.well-known/masque/udp/[::1]/443/", DisplayName = "Brackets")]
    [DataRow("/.well-known/masque/udp/1%3A2%3A3/443/", DisplayName = "Colons that are no IPv6 literal")]
    [DataRow("/.well-known/masque/udp/%3A%3A1/%34%34%33x/", DisplayName = "A port with a stray letter")]
    public void Classify_UdpPathWithAVariableThatDoesNotParse_IsMalformed(string path)
    {
        var classified = MasqueUriTemplates.Classify(path, string.Empty);

        Assert.AreEqual(MasquePathKind.MalformedUdpVariable, classified.Kind);
        Assert.AreEqual(string.Empty, classified.TargetText);
    }

    [TestMethod]
    [DataRow("/")]
    [DataRow("/index.html")]
    [DataRow("/.well-known/masque/udp/host/443", DisplayName = "No closing slash")]
    [DataRow("/.well-known/masque/udp/host/443/extra/", DisplayName = "A third variable")]
    [DataRow("/.well-known/masque/udp/host/", DisplayName = "One variable")]
    [DataRow("/.well-known/masque/other/host/443/")]
    [DataRow("/.well-known/masque/ip/target/17", DisplayName = "An ip path without its closing slash")]
    public void Classify_PathOutsideBothTemplates_IsOutside(string path)
    {
        var classified = MasqueUriTemplates.Classify(path, string.Empty);

        Assert.AreEqual(MasquePathKind.OutsideTemplates, classified.Kind);
    }

    [TestMethod]
    [DataRow("/.well-known/masque/ip/*/*/")]
    [DataRow("/.well-known/masque/ip/192.0.2.0%2F24/17/")]
    public void Classify_IpPathOfTheTemplate_IsTheIpTemplate(string path)
    {
        var classified = MasqueUriTemplates.Classify(path, string.Empty);

        Assert.AreEqual(MasquePathKind.IpTemplate, classified.Kind);
    }

    [TestMethod]
    [DataRow("/p")]
    [DataRow("/p/")]
    public void Classify_ListenPathPrefix_PutsBothTemplatesUnderIt(string prefix)
    {
        Assert.AreEqual(MasquePathKind.UdpTarget, MasqueUriTemplates.Classify("/p/.well-known/masque/udp/h/1/", prefix).Kind);
        Assert.AreEqual(MasquePathKind.IpTemplate, MasqueUriTemplates.Classify("/p/.well-known/masque/ip/*/*/", prefix).Kind);
        Assert.AreEqual(MasquePathKind.OutsideTemplates, MasqueUriTemplates.Classify("/.well-known/masque/udp/h/1/", prefix).Kind);
    }
}
