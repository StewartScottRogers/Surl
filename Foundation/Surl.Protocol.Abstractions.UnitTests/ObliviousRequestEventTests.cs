using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class ObliviousRequestEventTests
{
    [TestMethod]
    public void WriteMembers_AnInnerRequest_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var answered = new ObliviousRequestEvent(9, "http", "https", "GET", "example.test", "/hello.txt", 200);

        answered.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "9"), ("Scheme", "http"), ("InnerScheme", "https"), ("Method", "GET"), ("Authority", "example.test"),
                ("Path", "/hello.txt"), ("Status", "200"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_AnEvent_SaysItsExchangeAndOuterSchemeAndHasNoAccount()
    {
        SurlEvent answered = new ObliviousRequestEvent(null, "https", "http", "POST", string.Empty, "/", 404);

        Assert.IsNull(answered.ExchangeId);
        Assert.AreEqual("https", answered.Scheme);
        Assert.IsNull(answered.Account);
        Assert.AreEqual("oblivious_request", answered.KindName);
    }

    [TestMethod]
    public void Members_HoldNoKeyNonceCiphertextFieldOrBody()
    {
        var properties = typeof(ObliviousRequestEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract")
            .ToArray();

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
        Assert.IsEmpty(properties.Select(property => property.Name)
            .Where(name => new[] { "Key", "Nonce", "Cipher", "Payload", "Secret", "Address", "Client", "Field", "Body", "Query" }.Any(word => name.Contains(word, StringComparison.Ordinal))));
    }
}
