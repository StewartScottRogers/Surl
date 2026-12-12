namespace Surl.Protocol.Http;

/// <summary>The spent set's forgetting and restoring, which the <c>privacy_pass</c> store uses (ADR-0224 decision 6, BL-2810).</summary>
[TestClass]
public sealed class PrivacyPassSpentTokensTests
{
    private static byte[] Nonce(byte first)
    {
        var nonce = new byte[32];
        nonce[0] = first;

        return nonce;
    }

    [TestMethod]
    public void Forget_ASpentNonceInEitherCase_LetsItBeSpentAgainAndKeepsTheOthersInOrder()
    {
        var spent = new PrivacyPassSpentTokens();
        spent.Spend(Nonce(0xAB));
        spent.Spend(Nonce(0xCD));
        spent.Spend(Nonce(0xEF));

        var forgotten = spent.Forget(Convert.ToHexString(Nonce(0xCD)).ToLowerInvariant());

        Assert.IsTrue(forgotten);
        CollectionAssert.AreEqual(new[] { Convert.ToHexString(Nonce(0xAB)), Convert.ToHexString(Nonce(0xEF)) }, spent.Nonces().ToArray());
        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, spent.Spend(Nonce(0xCD)));
    }

    [TestMethod]
    public void Forget_ANonceThatIsNotSpent_ChangesNothing()
    {
        var spent = new PrivacyPassSpentTokens();
        spent.Spend(Nonce(1));

        Assert.IsFalse(spent.Forget(Convert.ToHexString(Nonce(2))));
        Assert.AreEqual(1, spent.Count);
    }

    [TestMethod]
    public void Forget_ANullNonce_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassSpentTokens().Forget(null!));
    }

    [TestMethod]
    public void Replace_AListOfNonces_MakesTheSetHoldExactlyThemInOrder()
    {
        var spent = new PrivacyPassSpentTokens();
        spent.Spend(Nonce(9));
        string[] nonces = [Convert.ToHexString(Nonce(1)), Convert.ToHexString(Nonce(2))];

        spent.Replace(nonces);

        CollectionAssert.AreEqual(nonces, spent.Nonces().ToArray());
        Assert.AreEqual(PrivacyPassSpendOutcome.AlreadySpent, spent.Spend(Nonce(2)));
        Assert.AreEqual(PrivacyPassSpendOutcome.Spent, spent.Spend(Nonce(9)));
    }

    [TestMethod]
    public void Replace_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PrivacyPassSpentTokens().Replace(null!));
    }
}
