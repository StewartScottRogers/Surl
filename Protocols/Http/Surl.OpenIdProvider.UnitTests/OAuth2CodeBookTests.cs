namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2CodeBookTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Redeem_LiveCodeOfTheClient_IsRedeemedOnceWithWhatItWasBoundTo()
    {
        var (book, _) = Make();
        var issued = book.Issue(Bound("app"));

        var first = book.Redeem(issued.Value, "app");
        var second = book.Redeem(issued.Value, "app");

        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Redeemed, first.Outcome);
        Assert.AreEqual("alice", first.Code!.Subject);
        Assert.AreEqual("code-1", first.CodeId);
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Reused, second.Outcome);
    }

    [TestMethod]
    public void Redeem_UnknownCode_IsNotRedeemable()
    {
        var (book, _) = Make();

        Assert.AreEqual(OAuth2CodeRedemptionOutcome.NotRedeemable, book.Redeem("nope", "app").Outcome);
    }

    [TestMethod]
    public void Redeem_AnotherClientsCode_IsNotRedeemableAndIsNotSpent()
    {
        var (book, _) = Make();
        var issued = book.Issue(Bound("app"));

        var stolen = book.Redeem(issued.Value, "other");
        var owner = book.Redeem(issued.Value, "app");

        Assert.AreEqual(OAuth2CodeRedemptionOutcome.NotRedeemable, stolen.Outcome);
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Redeemed, owner.Outcome);
    }

    [TestMethod]
    public void Redeem_AtTheSixtiethSecond_IsExpired_AndTheSecondBefore_IsLive()
    {
        var (book, clock) = Make();
        var issued = book.Issue(Bound("app"));
        var late = book.Issue(Bound("app"));
        clock.Advance(TimeSpan.FromSeconds(OAuth2CodeBook.CodeLifetimeSeconds - 1));

        var before = book.Redeem(issued.Value, "app");
        clock.Advance(TimeSpan.FromSeconds(1));
        var after = book.Redeem(late.Value, "app");

        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Redeemed, before.Outcome);
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.NotRedeemable, after.Outcome);
    }

    [TestMethod]
    public void Redeem_ReusedCode_NamesTheTokensItMade()
    {
        var (book, _) = Make();
        var issued = book.Issue(Bound("app"));
        book.Redeem(issued.Value, "app");
        book.AttachToken(issued.Id, "token-7");

        var reused = book.Redeem(issued.Value, "app");

        CollectionAssert.AreEqual(new[] { "token-7" }, reused.TokenIdsToRevoke.ToArray());
        Assert.AreEqual(issued.Id, reused.CodeId);
    }

    [TestMethod]
    public void List_ShowsStatesAndIdsInOrderButNeverAValue()
    {
        var (book, clock) = Make();
        var issued = Enumerable.Range(0, 11).Select(_ => book.Issue(Bound("app"))).ToList();
        book.Redeem(issued[1].Value, "app");
        clock.Advance(TimeSpan.FromSeconds(OAuth2CodeBook.CodeLifetimeSeconds));
        var fresh = book.Issue(Bound("app"));

        var list = book.List();

        CollectionAssert.AreEqual(Enumerable.Range(1, 12).Select(number => "code-" + number).ToArray(), list.Select(code => code.Id).ToArray());
        Assert.AreEqual(OAuth2CodeState.Expired, list[0].State);
        Assert.AreEqual(OAuth2CodeState.Used, list[1].State);
        Assert.AreEqual(fresh.Id, list[11].Id);
        Assert.AreEqual(OAuth2CodeState.Pending, list[11].State);
        Assert.AreEqual("read", list[11].Scope);
        Assert.IsFalse(list.Any(code => code.ToString()!.Contains(fresh.Value, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Reset_DropsEveryCodeAndRestartsTheNumbering()
    {
        var (book, _) = Make();
        var issued = book.Issue(Bound("app"));

        book.Reset();
        var again = book.Issue(Bound("app"));

        Assert.AreEqual("code-1", again.Id);
        Assert.HasCount(1, book.List());
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Redeemed, book.Redeem(again.Value, "app").Outcome);
        Assert.AreNotEqual(issued.Value, again.Value);
    }

    private static (OAuth2CodeBook Book, ManualTimeProvider Clock) Make()
    {
        var clock = new ManualTimeProvider(Start);

        return (new OAuth2CodeBook(clock, new SeededProviderRandom(7)), clock);
    }

    private static OAuth2CodeIssue Bound(string clientId) =>
        new(clientId, "https://app.example/cb", "alice", "read", PkceTests.AppendixBChallenge, "S256", null, Start, new Dictionary<string, string>());
}
