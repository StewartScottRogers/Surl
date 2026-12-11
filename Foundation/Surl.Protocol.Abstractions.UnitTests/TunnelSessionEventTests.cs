using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class TunnelSessionEventTests
{
    [TestMethod]
    public void WriteMembers_ASession_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var tunnel = new TunnelSessionEvent(9, "wireguard", "a2V5", TunnelSessionEvent.Rekeyed, 2, 3, 4, 5);

        tunnel.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "9"), ("Scheme", "wireguard"), ("PeerPublicKey", "a2V5"), ("State", "rekeyed"),
                ("PacketsReceived", "2"), ("PacketsSent", "3"), ("BytesReceived", "4"), ("BytesSent", "5"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_ASession_SaysItsExchangeAndSchemeAndHasNoAccount()
    {
        SurlEvent tunnel = new TunnelSessionEvent(null, "wireguard", "a2V5", TunnelSessionEvent.Ended, 0, 0, 0, 0);

        Assert.IsNull(tunnel.ExchangeId);
        Assert.AreEqual("wireguard", tunnel.Scheme);
        Assert.IsNull(tunnel.Account);
        Assert.AreEqual("tunnel_session", tunnel.KindName);
    }

    [TestMethod]
    public void States_AreEstablishedRekeyedAndEnded()
    {
        Assert.AreEqual("established", TunnelSessionEvent.Established);
        Assert.AreEqual("rekeyed", TunnelSessionEvent.Rekeyed);
        Assert.AreEqual("ended", TunnelSessionEvent.Ended);
    }

    [TestMethod]
    public void Members_HoldNoKeyMaterialOrPacketBytes()
    {
        var properties = typeof(TunnelSessionEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract")
            .ToArray();

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
        Assert.IsEmpty(properties.Select(property => property.Name)
            .Where(name => new[] { "Private", "Secret", "Nonce", "Payload", "Packet" }.Any(word => name.Equals(word, StringComparison.Ordinal) || name.StartsWith(word, StringComparison.Ordinal) && !name.StartsWith("Packets", StringComparison.Ordinal))));
    }
}
