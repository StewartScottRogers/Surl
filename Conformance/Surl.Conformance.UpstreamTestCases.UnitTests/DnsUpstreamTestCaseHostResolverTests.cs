namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class DnsUpstreamTestCaseHostResolverTests
{
    [TestMethod]
    [TestCategory("Integration")]
    public void ResolvesToIPv6Address_AnIPv6Literal_IsTrueWhereTheSystemSupportsIPv6AndAnUnknownNameIsFalse()
    {
        var resolver = new DnsUpstreamTestCaseHostResolver();

        Assert.AreEqual(System.Net.Sockets.Socket.OSSupportsIPv6, resolver.ResolvesToIPv6Address("::1"));
        Assert.IsFalse(resolver.ResolvesToIPv6Address("no-such-host.invalid"));
    }
}
