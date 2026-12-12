namespace Surl.Dpop.UnitTests;

[TestClass]
public class DpopProofReasonTests
{
    [TestMethod]
    public void NameOf_JtiReplayed_IsLowerCaseWordsJoinedByHyphens()
    {
        Assert.AreEqual("jti-replayed", DpopProofReason.JtiReplayed.NameOf());
        Assert.AreEqual("valid", DpopProofReason.Valid.NameOf());
    }

    [TestMethod]
    public void NameOf_EveryReason_IsAUniqueHyphenatedLowerCaseName()
    {
        var names = Enum.GetValues<DpopProofReason>().Select(reason => reason.NameOf()).ToList();

        Assert.HasCount(names.Distinct().Count(), names);
        Assert.IsTrue(names.All(name => name.All(character => char.IsAsciiLetterLower(character) || character == '-')));
    }

    [TestMethod]
    public void Result_ValidAndRefused_ReportIsValid()
    {
        Assert.IsTrue(new DpopProofResult(DpopProofReason.Valid, "t").IsValid);
        Assert.IsFalse(new DpopProofResult(DpopProofReason.BadSignature, null).IsValid);
    }
}
