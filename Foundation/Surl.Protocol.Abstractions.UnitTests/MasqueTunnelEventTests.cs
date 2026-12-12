using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class MasqueTunnelEventTests
{
    [TestMethod]
    public void WriteMembers_ATunnel_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var tunnel = new MasqueTunnelEvent(9, MasqueTunnelEvent.ConnectUdp, "example.test:53", MasqueTunnelEvent.Closed, 2, 3, 4, 5);

        tunnel.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "9"), ("Scheme", "masque"), ("TunnelKind", "connect-udp"), ("Target", "example.test:53"), ("State", "closed"),
                ("DatagramsFromClient", "2"), ("DatagramsToClient", "3"), ("BytesFromClient", "4"), ("BytesToClient", "5"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_ATunnel_SaysItsExchangeAndSchemeAndHasNoAccount()
    {
        SurlEvent tunnel = new MasqueTunnelEvent(null, MasqueTunnelEvent.ConnectIp, "10.0.0.1 any", MasqueTunnelEvent.Opened, 0, 0, 0, 0);

        Assert.IsNull(tunnel.ExchangeId);
        Assert.AreEqual("masque", tunnel.Scheme);
        Assert.IsNull(tunnel.Account);
        Assert.AreEqual("masque_tunnel", tunnel.KindName);
    }

    [TestMethod]
    public void Constants_AreTheKindsAndStatesTheAdrNames()
    {
        Assert.AreEqual("connect-udp", MasqueTunnelEvent.ConnectUdp);
        Assert.AreEqual("connect-ip", MasqueTunnelEvent.ConnectIp);
        Assert.AreEqual("opened", MasqueTunnelEvent.Opened);
        Assert.AreEqual("refused", MasqueTunnelEvent.Refused);
        Assert.AreEqual("closed", MasqueTunnelEvent.Closed);
    }

    [TestMethod]
    public void Members_HoldNoPayloadLoginOrCredential()
    {
        var properties = typeof(MasqueTunnelEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract")
            .ToArray();

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
        Assert.IsEmpty(properties.Select(property => property.Name)
            .Where(name => new[] { "Payload", "Login", "Password", "Credential", "Authorization", "Address", "Token" }.Any(word => name.Contains(word, StringComparison.Ordinal))));
    }
}
