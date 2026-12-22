using System.Reflection;

namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class DpopEventTests
{
    [TestMethod]
    public void WriteMembers_ARefusedProof_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();
        var refused = new DpopEvent(9, DpopEvent.ProofRefused, "/hello.txt", "AB12", "jti-replayed");

        refused.WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "9"), ("Action", "proof_refused"), ("Path", "/hello.txt"), ("Thumbprint", "AB12"), ("Reason", "jti-replayed"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_AnEvent_SaysItsExchangeAndHasNoSchemeOrAccount()
    {
        SurlEvent accepted = new DpopEvent(null, DpopEvent.ProofAccepted, "/", "AB12", string.Empty);

        Assert.IsNull(accepted.ExchangeId);
        Assert.IsNull(accepted.Scheme);
        Assert.IsNull(accepted.Account);
        Assert.AreEqual("dpop", accepted.KindName);
    }

    [TestMethod]
    public void Members_HoldNoProofTokenNonceJtiOrSignature()
    {
        var properties = typeof(DpopEvent)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(property => property.Name != "EqualityContract")
            .ToArray();

        Assert.IsEmpty(properties.Where(property => property.PropertyType == typeof(byte[]) || property.PropertyType == typeof(ReadOnlyMemory<byte>)));
        Assert.IsEmpty(properties.Select(property => property.Name)
            .Where(name => new[] { "Proof", "Token", "Nonce", "Jti", "Signature", "Private" }.Any(word => name.Contains(word, StringComparison.Ordinal))));
    }

    [TestMethod]
    public void Actions_AreTheFiveAdr0223Names()
    {
        CollectionAssert.AreEqual(
            new[] { "proof_accepted", "proof_refused", "token_refused", "nonce_issued", "token_bound" },
            new[] { DpopEvent.ProofAccepted, DpopEvent.ProofRefused, DpopEvent.TokenRefused, DpopEvent.NonceIssued, DpopEvent.TokenBound });
    }
}
