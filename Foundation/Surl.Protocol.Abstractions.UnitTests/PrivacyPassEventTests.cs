using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class PrivacyPassEventTests
{
    [TestMethod]
    public void WriteMembers_ARefusedToken_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var refused = new PrivacyPassEvent(9, PrivacyPassAction.TokenRefused, "/hello.txt", "AB12", "already-spent");

        refused.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "9"), ("Action", "TokenRefused"), ("Path", "/hello.txt"), ("KeyId", "AB12"), ("Reason", "already-spent"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_AnEvent_SaysItsExchangeAndHasNoSchemeOrAccount()
    {
        SurlEvent challenge = new PrivacyPassEvent(null, PrivacyPassAction.ChallengeSent, "/", "AB12", string.Empty);

        Assert.IsNull(challenge.ExchangeId);
        Assert.IsNull(challenge.Scheme);
        Assert.IsNull(challenge.Account);
        Assert.AreEqual("privacy_pass", challenge.KindName);
    }

    [TestMethod]
    public void Members_HoldNoNonceTokenSignatureOrPrivateKey()
    {
        var properties = typeof(PrivacyPassEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract")
            .ToArray();

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
        Assert.IsEmpty(properties.Select(property => property.Name)
            .Where(name => new[] { "Nonce", "Token", "Signature", "Private", "Blinded", "Authenticator" }.Any(word => name.Contains(word, StringComparison.Ordinal))));
    }

    [TestMethod]
    public void Actions_AreTheFiveAdr0224Names()
    {
        CollectionAssert.AreEqual(
            new[]
            {
                PrivacyPassAction.ChallengeSent,
                PrivacyPassAction.TokenIssued,
                PrivacyPassAction.IssuanceRefused,
                PrivacyPassAction.TokenAccepted,
                PrivacyPassAction.TokenRefused,
            },
            Enum.GetValues<PrivacyPassAction>());
    }
}
