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

    [TestMethod]
    public void Changed_IssueAndFirstRedeem_NameTheClientAndCodeIdNeverTheValue()
    {
        var (book, _) = Make();
        List<OAuth2BookChange> changes = [];
        book.Changed += changes.Add;

        var issued = book.Issue(Bound("app"));
        book.Redeem(issued.Value, "app");
        book.Redeem(issued.Value, "app");
        book.Redeem("nope", "app");

        CollectionAssert.AreEqual(new[] { "client/app/code/code-1", "client/app/code/code-1" }, changes.Select(change => change.Name).ToArray());
        Assert.IsTrue(changes.All(change => change.Kind == OAuth2BookChangeKind.Written));
    }

    [TestMethod]
    public void SnapshotAndRestore_KeepHashRemainingLifetimeAndUse_SoARestoredCodeRedeemsOnce()
    {
        var (book, clock) = Make();
        var live = book.Issue(Bound("app"));
        var used = book.Issue(Bound("app"));
        book.Redeem(used.Value, "app");
        book.AttachToken(used.Id, "token-3");
        clock.Advance(TimeSpan.FromSeconds(20));
        var snapshot = book.Snapshot();
        book.Reset();
        clock.Advance(TimeSpan.FromHours(1));

        book.Restore(snapshot);

        CollectionAssert.AreEqual(new[] { 40, 40 }, snapshot.Codes.Select(code => code.RemainingSeconds).ToArray());
        Assert.AreEqual(2, snapshot.IssuedCount);
        Assert.DoesNotContain(live.Value, string.Join(' ', snapshot.Codes.Select(code => code.ValueSha256)));
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Redeemed, book.Redeem(live.Value, "app").Outcome);
        Assert.AreEqual(OAuth2CodeRedemptionOutcome.Reused, book.Redeem(live.Value, "app").Outcome);
        CollectionAssert.AreEqual(new[] { "token-3" }, book.Redeem(used.Value, "app").TokenIdsToRevoke.ToArray());
        Assert.AreEqual("code-3", book.Issue(Bound("app")).Id);
    }

    [TestMethod]
    public void Reset_RefusesACodeIssuedBefore_AndNumbersAgain()
    {
        var (book, _) = Make();
        var issued = book.Issue(Bound("app"));

        book.Reset();

        Assert.AreEqual(OAuth2CodeRedemptionOutcome.NotRedeemable, book.Redeem(issued.Value, "app").Outcome);
        Assert.AreEqual("code-1", book.Issue(Bound("app")).Id);
    }

    [TestMethod]
    public void Issue_APlainChallenge_IsHeldSoNoSnapshotHoldsTheVerifierYetTheVerifierStillProves()
    {
        var (book, _) = Make();
        var verifier = PkceTests.AppendixBChallenge;
        var issued = book.Issue(Bound("app") with { CodeChallenge = verifier, CodeChallengeMethod = "plain" });

        var snapshot = book.Snapshot();
        var bound = book.Redeem(issued.Value, "app").Code!;

        Assert.IsFalse(snapshot.Codes.Any(code => code.Issue.CodeChallenge == verifier));
        Assert.IsTrue(Pkce.Verifies(verifier, bound.CodeChallenge, bound.CodeChallengeMethod));
        Assert.IsFalse(Pkce.Verifies(verifier + "x", bound.CodeChallenge, bound.CodeChallengeMethod));
    }

    [TestMethod]
    public void Snapshot_AnExpiredCode_HoldsZeroSecondsRemaining()
    {
        var (book, clock) = Make();
        book.Issue(Bound("app"));
        clock.Advance(TimeSpan.FromSeconds(90));

        Assert.AreEqual(0, book.Snapshot().Codes.Single().RemainingSeconds);
    }

    private static (OAuth2CodeBook Book, ManualTimeProvider Clock) Make()
    {
        var clock = new ManualTimeProvider(Start);

        return (new OAuth2CodeBook(clock, new SeededProviderRandom(7)), clock);
    }

    private static OAuth2CodeIssue Bound(string clientId) =>
        new(clientId, "https://app.example/cb", "alice", "read", PkceTests.AppendixBChallenge, "S256", null, Start, new Dictionary<string, string>());
}
