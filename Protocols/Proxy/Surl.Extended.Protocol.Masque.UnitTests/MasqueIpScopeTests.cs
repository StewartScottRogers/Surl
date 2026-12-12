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
    public void TryCreate_Ipv6Ranges_AreNotAdvertisedYet()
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
    [DataRow("2001:db8::42", OriginConnectionFailure.Unreachable, DisplayName = "IPv6 waits for BL-2799")]
    [DataRow("target.example", OriginConnectionFailure.HostNotFound, DisplayName = "A name has no resolver here")]
    public void TryCreate_TargetThatCannotBeServed_SaysWhy(string target, OriginConnectionFailure expected)
    {
        var scope = MasqueIpScope.TryCreate(target, 0, MasqueIpSettings.Default, out var failure);

        Assert.IsNull(scope);
        Assert.AreEqual(expected, failure);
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
