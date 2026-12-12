using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class ObliviousDnsEventTests
{
    [TestMethod]
    public void WriteMembers_ATarget_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var answered = new ObliviousDnsEvent(9, ObliviousDnsEvent.Target, "www.example.test", "A", "NOERROR", null, null, 200);

        answered.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "9"), ("Scheme", "dns"), ("Role", "target"), ("Name", "www.example.test"), ("RecordType", "A"),
                ("ResponseCode", "NOERROR"), ("TargetHost", null), ("TargetPath", null), ("Status", "200"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_AnEvent_SaysItsExchangeAndSchemeAndHasNoAccount()
    {
        SurlEvent answered = new ObliviousDnsEvent(null, ObliviousDnsEvent.Proxy, null, null, null, "target.test:443", "/dns-query", 200);

        Assert.IsNull(answered.ExchangeId);
        Assert.AreEqual("dns", answered.Scheme);
        Assert.IsNull(answered.Account);
        Assert.AreEqual("oblivious_dns", answered.KindName);
        Assert.AreEqual("proxy", ObliviousDnsEvent.Proxy);
    }

    [TestMethod]
    public void Members_HoldNoKeyNonceCiphertextOrPayload()
    {
        var properties = typeof(ObliviousDnsEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract")
            .ToArray();

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
        Assert.IsEmpty(properties.Select(property => property.Name)
            .Where(name => new[] { "Key", "Nonce", "Cipher", "Payload", "Secret", "Address", "Client" }.Any(word => name.Contains(word, StringComparison.Ordinal))));
    }
}
