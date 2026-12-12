using System.Net;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The capsules of RFC 9484 section 4.7, byte by byte.</summary>
[TestClass]
public sealed class MasqueIpCapsulesTests
{
    [TestMethod]
    public void AddressAssign_Ipv4AndIpv6_WriteTheirVersionAndFullPrefix()
    {
        var capsule = MasqueIpCapsules.AddressAssign([new(0, IPAddress.Parse("10.78.0.2")), new(5, IPAddress.IPv6Any)]);

        Assert.AreEqual(1UL, capsule.Type);
        Assert.AreEqual("00" + "04" + "0A4E0002" + "20" + "05" + "06" + "00000000000000000000000000000000" + "80", Convert.ToHexString(capsule.Value));
    }

    [TestMethod]
    public void AddressAssign_NoAddress_IsEmpty()
    {
        Assert.IsEmpty(MasqueIpCapsules.AddressAssign([]).Value);
    }

    [TestMethod]
    public void RouteAdvertisement_Ranges_WriteVersionStartEndAndProtocol()
    {
        var scope = MasqueIpScope.TryCreate("*", 6, MasqueIpSettings.Default with { AllowedRanges = [(IPAddress.Parse("192.0.2.0"), 24), (IPAddress.Parse("127.0.0.0"), 8)] }, out _)!;

        var capsule = MasqueIpCapsules.RouteAdvertisement(scope);

        Assert.AreEqual(3UL, capsule.Type);
        Assert.AreEqual("04" + "7F000000" + "7FFFFFFF" + "06" + "04" + "C0000200" + "C00002FF" + "06", Convert.ToHexString(capsule.Value));
    }

    [TestMethod]
    public void RouteAdvertisement_Ipv4RangesThenIpv6Ranges_WriteEachWithItsVersionAndLength()
    {
        var settings = MasqueIpSettings.DefaultWithIpv6 with { AllowedRanges = [(IPAddress.Parse("2001:db8::"), 32), (IPAddress.IPv6Loopback, 128), (IPAddress.Parse("127.0.0.0"), 8)] };
        var scope = MasqueIpScope.TryCreate("*", 17, settings, out _)!;

        var capsule = MasqueIpCapsules.RouteAdvertisement(scope);

        Assert.AreEqual(3UL, capsule.Type);
        Assert.AreEqual(
            "04" + "7F000000" + "7FFFFFFF" + "11"
            + "06" + "00000000000000000000000000000001" + "00000000000000000000000000000001" + "11"
            + "06" + "20010DB8000000000000000000000000" + "20010DB8FFFFFFFFFFFFFFFFFFFFFFFF" + "11",
            Convert.ToHexString(capsule.Value),
            "RFC 9484 section 4.7.3: IP version, start, end (inclusive) and protocol; IPv4 before IPv6, each ascending.");
    }

    [TestMethod]
    public void TryReadAddressRequests_TwoRequestsOneOfThemAnIpv6Prefix_ReadsBoth()
    {
        var requests = MasqueIpCapsules.TryReadAddressRequests(Convert.FromHexString("4001" + "04" + "0A000000" + "18" + "02" + "06" + "20010DB8000000000000000000000000" + "20"));

        Assert.AreEqual(2, requests!.Count);
        Assert.AreEqual(1UL, requests[0].RequestId);
        Assert.AreEqual(4, requests[0].Version);
        Assert.AreEqual(24, requests[0].PrefixLength);
        Assert.AreEqual(2UL, requests[1].RequestId);
        Assert.AreEqual(16, requests[1].Address.Length);
    }
}
