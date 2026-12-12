namespace Surl.Protocol.Abstractions;

[TestClass]
public sealed class ClientHintRuleAppliedEventTests
{
    [TestMethod]
    public void WriteMembers_ARuleApplied_WritesEveryMemberInOrder()
    {
        var writer = new RecordingSurlEventMemberWriter();

        new ClientHintRuleAppliedEvent(4, "http", "/", 2, "Sec-CH-UA-Mobile", "?1", "/mobile.html").WriteMembers(writer);

        CollectionAssert.AreEqual(
            new (string Name, string? Value)[]
            {
                ("ExchangeId", "4"), ("Scheme", "http"), ("Path", "/"), ("RuleNumber", "2"),
                ("Field", "Sec-CH-UA-Mobile"), ("Value", "?1"), ("File", "/mobile.html"),
            },
            writer.Members);
    }

    [TestMethod]
    public void Facts_NoRuleMatched_SaysItsExchangeAndSchemeAndHasNoAccount()
    {
        SurlEvent applied = new ClientHintRuleAppliedEvent(null, "https", "/", 0, string.Empty, string.Empty, string.Empty);

        Assert.IsNull(applied.ExchangeId);
        Assert.AreEqual("https", applied.Scheme);
        Assert.IsNull(applied.Account);
        Assert.AreEqual("client_hint_rule_applied", applied.KindName);
    }

    [TestMethod]
    public void Value_OverTheBound_IsCutWithoutHalfASurrogatePair()
    {
        var applied = new ClientHintRuleAppliedEvent(2, "https", "/", 1, "f", new string('x', 255) + "😀", "/a");

        Assert.AreEqual(new string('x', 255), applied.Value);
    }

    [TestMethod]
    public void Value_CutEndingInAHighSurrogate_DropsIt()
    {
        var applied = new ClientHintRuleAppliedEvent(2, "https", "/", 1, "f", new string('x', 253) + "😀", "/a");

        Assert.AreEqual(new string('x', 253), applied.Value);
    }

    [TestMethod]
    public void Value_WithinTheBound_IsKept()
    {
        var applied = new ClientHintRuleAppliedEvent(2, "https", "/", 1, "f", new string('x', 256), "/a");

        Assert.AreEqual(new string('x', 256), applied.Value);
    }
}
