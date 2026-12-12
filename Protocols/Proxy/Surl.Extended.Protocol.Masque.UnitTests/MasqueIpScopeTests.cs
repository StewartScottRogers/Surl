using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>What a CONNECT-IP request's <c>target</c> and <c>ipproto</c> narrow the advertised routes to (RFC 9484 sections 3 and 4.6).</summary>
[TestClass]
public sealed class MasqueIpScopeTests
{
    private static MasqueIpSettings Settings(params (string Network, int Prefix)[] ranges) =>
        MasqueIpSettings.Default with { AllowedRanges = [.. ranges.Select(range => (IPAddress.Parse(range.Network), range.Prefix))] };

    [TestMethod]
    public void TryCreate_Wildcard_IsEveryAllowedRangeMergedAndSorted()
    {
        var settings = Settings(("192.0.2.0", 24), ("127.0.0.0", 8), ("127.5.0.0", 16), ("192.0.3.0", 24), ("10.0.0.0", 0));

        var scope = MasqueIpScope.TryCreate("*", MasquePathClass.AnyIpProtocol, settings, out _);

        Assert.AreEqual(1, scope!.Ranges.Count, "A range of 0.0.0.0/0 swallows the rest.");
        Assert.AreEqual((0u, uint.MaxValue), scope.Ranges[0]);
        Assert.AreEqual(0, scope.IpProtocol);
    }

    [TestMethod]
    public void TryCreate_AdjacentRanges_AreJoinedAndSeparateOnesKept()
    {
        var settings = Settings(("192.0.3.0", 24), ("192.0.2.0", 24), ("127.0.0.0", 8));

        var scope = MasqueIpScope.TryCreate("*", 17, settings, out _);

        CollectionAssert.AreEqual(new[] { (0x7F000000u, 0x7FFFFFFFu), (0xC0000200u, 0xC00003FFu) }, scope!.Ranges.ToArray());
        Assert.AreEqual(17, scope.IpProtocol);
    }

    [TestMethod]
    public void TryCreate_Ipv6Ranges_AreNotAdvertisedWhenTheTunnelCarriesNoIpv6()
    {
        var settings = MasqueIpSettings.Default with { AllowedRanges = [(IPAddress.IPv6Loopback, 128), (IPAddress.Parse("127.0.0.0"), 8)] };

        var scope = MasqueIpScope.TryCreate("*", 0, settings, out _);

        Assert.AreEqual(1, scope!.Ranges.Count);
    }

    [TestMethod]
    [DataRow("127.0.0.5", 0x7F000005u, 0x7F000005u, DisplayName = "An address is a /32")]
    [DataRow("127.0.0.0/24", 0x7F000000u, 0x7F0000FFu, DisplayName = "A prefix inside an allowed range")]
    [DataRow("0.0.0.0/0", 0x7F000000u, 0x7FFFFFFFu, DisplayName = "A prefix wider than the allowed range is cut to it")]
    public void TryCreate_TargetInsideTheAllowedRanges_IsNarrowedToIt(string target, uint start, uint end)
    {
        var scope = MasqueIpScope.TryCreate(target, 0, MasqueIpSettings.Default, out _);

        Assert.AreEqual((start, end), scope!.Ranges.Single());
    }

    [TestMethod]
    [DataRow("8.8.8.8", OriginConnectionFailure.NotAllowed, DisplayName = "An address the rule refuses")]
    [DataRow("8.8.8.0/24", OriginConnectionFailure.NotAllowed, DisplayName = "A prefix the rule refuses")]
    [DataRow("2001:db8::42", OriginConnectionFailure.Unreachable, DisplayName = "IPv6 when the tunnel carries none")]
    [DataRow("target.example", OriginConnectionFailure.HostNotFound, DisplayName = "A name has no resolver here")]
    public void TryCreate_TargetThatCannotBeServed_SaysWhy(string target, OriginConnectionFailure expected)
    {
        var scope = MasqueIpScope.TryCreate(target, 0, MasqueIpSettings.Default, out var failure);

        Assert.IsNull(scope);
        Assert.AreEqual(expected, failure);
    }

    private static MasqueIpSettings Settings6(params (string Network, int Prefix)[] ranges) =>
        MasqueIpSettings.DefaultWithIpv6 with { AllowedRanges = [.. ranges.Select(range => (IPAddress.Parse(range.Network), range.Prefix))] };

    [TestMethod]
    public void TryCreate_WildcardWithIpv6_HoldsBothFamiliesMergedAndSorted()
    {
        var settings = Settings6(("fd00::", 8), ("::1", 128), ("fd01::", 16), ("fd00:1::", 32), ("fd00::", 7), ("127.0.0.0", 8));

        var scope = MasqueIpScope.TryCreate("*", 0, settings, out _)!;

        Assert.AreEqual((0x7F000000u, 0x7FFFFFFFu), scope.Ranges.Single());
        Assert.AreEqual(2, scope.Ranges6.Count);
        Assert.AreEqual((UInt128.One, UInt128.One), scope.Ranges6[0]);
        Assert.AreEqual(MasqueIpAddressNumber.Of6(IPAddress.Parse("fc00::")), scope.Ranges6[1].Start, "fc00::/7 swallows fd00::/8, fd01::/16 and fd00:1::/32.");
        Assert.AreEqual(MasqueIpAddressNumber.Of6(IPAddress.Parse("fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff")), scope.Ranges6[1].End);
    }

    [TestMethod]
    public void TryCreate_Ipv6RangeOfEverything_IsOneRangeFromZeroToTheLargestAddress()
    {
        var scope = MasqueIpScope.TryCreate("*", 0, Settings6(("::", 0), ("fd00::", 8)), out _)!;

        Assert.AreEqual((UInt128.Zero, UInt128.MaxValue), scope.Ranges6.Single());
    }

    [TestMethod]
    public void TryCreate_AdjacentIpv6Ranges_AreJoined()
    {
        var scope = MasqueIpScope.TryCreate("*", 0, Settings6(("fd00:1::", 32), ("fd00::", 32)), out _)!;

        Assert.AreEqual((MasqueIpAddressNumber.Of6(IPAddress.Parse("fd00::")), MasqueIpAddressNumber.Of6(IPAddress.Parse("fd00:1:ffff:ffff:ffff:ffff:ffff:ffff"))), scope.Ranges6.Single());
    }

    [TestMethod]
    [DataRow("::1", "::1", "::1", DisplayName = "An address is a /128")]
    [DataRow("fd00:5::/32", "fd00:5::", "fd00:5:ffff:ffff:ffff:ffff:ffff:ffff", DisplayName = "A prefix inside an allowed range")]
    [DataRow("::/0", "fd00::", "fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", DisplayName = "A prefix wider than the allowed range is cut to it")]
    public void TryCreate_Ipv6TargetInsideTheAllowedRanges_IsNarrowedToItAndAdvertisesNoIpv4(string target, string start, string end)
    {
        var scope = MasqueIpScope.TryCreate(target, 0, Settings6(("fd00::", 8), ("::1", 128)), out _)!;

        Assert.IsEmpty(scope.Ranges);
        var range = scope.Ranges6.Last();
        Assert.AreEqual((MasqueIpAddressNumber.Of6(IPAddress.Parse(start)), MasqueIpAddressNumber.Of6(IPAddress.Parse(end))), range);
    }

    [TestMethod]
    [DataRow("2001:db8::1", DisplayName = "An address the rule refuses")]
    [DataRow("2001:db8::/32", DisplayName = "A prefix the rule refuses")]
    public void TryCreate_Ipv6TargetTheRuleRefuses_IsNotAllowed(string target)
    {
        var scope = MasqueIpScope.TryCreate(target, 0, MasqueIpSettings.DefaultWithIpv6, out var failure);

        Assert.IsNull(scope);
        Assert.AreEqual(OriginConnectionFailure.NotAllowed, failure);
    }

    [TestMethod]
    public void TryCreate_Ipv4TargetWithIpv6Carried_AdvertisesNoIpv6()
    {
        var scope = MasqueIpScope.TryCreate("127.0.0.0/24", 0, MasqueIpSettings.DefaultWithIpv6, out _)!;

        Assert.AreEqual((0x7F000000u, 0x7F0000FFu), scope.Ranges.Single());
        Assert.IsEmpty(scope.Ranges6);
    }

    [TestMethod]
    public void Covers_Ipv6AddressAndProtocol_AreBothChecked_AndIcmpv6IsAlwaysAllowed()
    {
        var scope = MasqueIpScope.TryCreate("*", 17, MasqueIpSettings.DefaultWithIpv6, out _)!;

        Assert.IsTrue(scope.Covers(IPAddress.IPv6Loopback, 17));
        Assert.IsTrue(scope.Covers(IPAddress.IPv6Loopback, 58), "ICMPv6 is always allowed (RFC 9484 section 4.7.3).");
        Assert.IsFalse(scope.Covers(IPAddress.IPv6Loopback, 1), "Protocol 1 is ICMP for IPv4 only.");
        Assert.IsFalse(scope.Covers(IPAddress.IPv6Loopback, 6));
        Assert.IsFalse(scope.Covers(IPAddress.Parse("2001:db8::1"), 17));
        Assert.IsFalse(scope.Covers(IPAddress.Parse("::2"), 17), "Just above the one address.");
        Assert.IsFalse(scope.Covers(IPAddress.IPv6Any, 17), "Just below it.");
        Assert.IsTrue(MasqueIpScope.TryCreate("*", 0, MasqueIpSettings.DefaultWithIpv6, out _)!.Covers(IPAddress.IPv6Loopback, 6));
    }

    [TestMethod]
    public void Covers_Ipv6Address_IsOutOfScopeWhenTheTunnelCarriesNoIpv6()
    {
        var scope = MasqueIpScope.TryCreate("*", 0, MasqueIpSettings.Default, out _)!;

        Assert.IsFalse(scope.Covers(IPAddress.IPv6Loopback, 17));
    }

    [TestMethod]
    public void Covers_AddressAndProtocol_AreBothChecked_AndIcmpIsAlwaysAllowed()
    {
        var scope = MasqueIpScope.TryCreate("*", 17, MasqueIpSettings.Default, out _)!;

        Assert.IsTrue(scope.Covers(IPAddress.Parse("127.0.0.1"), 17));
        Assert.IsTrue(scope.Covers(IPAddress.Parse("127.0.0.1"), 1));
        Assert.IsFalse(scope.Covers(IPAddress.Parse("127.0.0.1"), 6));
        Assert.IsFalse(scope.Covers(IPAddress.Parse("8.8.8.8"), 17));
        Assert.IsTrue(MasqueIpScope.TryCreate("*", 0, MasqueIpSettings.Default, out _)!.Covers(IPAddress.Parse("127.0.0.1"), 6));
    }
}
