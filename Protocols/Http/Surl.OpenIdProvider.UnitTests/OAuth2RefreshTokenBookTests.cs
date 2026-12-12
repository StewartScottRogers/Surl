namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2RefreshTokenBookTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Issue_DrawsA32ByteBase64UrlValueFromTheRefreshTokenStreamAndNumbersTheIds()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());

        var first = book.Issue("app", "alice", "read");
        var second = book.Issue("app", "alice", "read");

        Assert.AreEqual(FixedProviderRandom.FirstThirtyTwoBytesBase64Url, first.Value);
        Assert.AreEqual("refresh-1", first.Id);
        Assert.AreEqual("refresh-2", second.Id);
    }

    [TestMethod]
    public void Redeem_ALiveRefreshToken_IsSpentAndGivesItsSubjectAndScopeOnce()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        var issued = book.Issue("app", "alice", "read write");

        var first = book.Redeem(issued.Value, "app", null);
        var second = book.Redeem(issued.Value, "app", null);

        Assert.AreEqual(new OAuth2RefreshRedemption(OAuth2RefreshOutcome.Redeemed, "alice", "read write"), first);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, second.Outcome);
    }

    [TestMethod]
    public void Redeem_AtTheInstantTheLifetimeEnds_IsInvalidButOneSecondEarlierIsRedeemed()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2RefreshTokenBook(clock, new SequentialProviderRandom(), lifetimeSeconds: 100);
        var early = book.Issue("app", "alice", null);
        var late = book.Issue("app", "alice", null);
        clock.Advance(TimeSpan.FromSeconds(99));

        var beforeExpiry = book.Redeem(early.Value, "app", null);
        clock.Advance(TimeSpan.FromSeconds(1));
        var atExpiry = book.Redeem(late.Value, "app", null);

        Assert.AreEqual(OAuth2RefreshOutcome.Redeemed, beforeExpiry.Outcome);
        Assert.AreEqual(OAuth2RefreshOutcome.Invalid, atExpiry.Outcome);
    }

    [TestMethod]
    public void Redeem_ScopeWithinOrBeyondTheGrant_IsRedeemedOrScopeExceededWithoutSpending()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        var issued = book.Issue("app", "alice", "read write");

        var beyond = book.Redeem(issued.Value, "app", "read admin");
        var within = book.Redeem(issued.Value, "app", "write");

        Assert.AreSame(OAuth2RefreshRedemption.ScopeExceeded, beyond);
        Assert.AreEqual(OAuth2RefreshOutcome.Redeemed, within.Outcome);
        Assert.AreEqual("read write", within.Scope);
    }

    [TestMethod]
    public void Revoke_ByIdOrUnknownId_IsRefusedAfterwardsOrFalse()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        var issued = book.Issue("app", "alice", null);

        var unknown = book.Revoke("refresh-9");
        var known = book.Revoke(issued.Id);

        Assert.IsFalse(unknown);
        Assert.IsTrue(known);
        Assert.AreSame(OAuth2RefreshRedemption.Invalid, book.Redeem(issued.Value, "app", null));
    }

    [TestMethod]
    public void Changed_IssueRedeemAndRevoke_NameTheRefreshTokenIdNeverItsValue()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new SequentialProviderRandom());
        var changes = new List<OAuth2BookChange>();
        book.Changed += changes.Add;
        var first = book.Issue("app", "alice", null);
        var second = book.Issue("app", "alice", null);

        book.Redeem(first.Value, "app", null);
        book.Redeem(first.Value, "app", null);
        book.Revoke(second.Id);

        CollectionAssert.AreEqual(
            new[]
            {
                new OAuth2BookChange(OAuth2BookChangeKind.Written, "client/app/refresh/refresh-1"),
                new OAuth2BookChange(OAuth2BookChangeKind.Written, "client/app/refresh/refresh-2"),
                new OAuth2BookChange(OAuth2BookChangeKind.Deleted, "client/app/refresh/refresh-1"),
                new OAuth2BookChange(OAuth2BookChangeKind.Deleted, "client/app/refresh/refresh-2"),
            },
            changes);
    }

    [TestMethod]
    public void Reset_DropsEveryRefreshTokenAndRestartsTheIds()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new SequentialProviderRandom());
        var before = book.Issue("app", "alice", null);

        book.Reset();
        var after = book.Issue("app", "alice", null);

        Assert.AreSame(OAuth2RefreshRedemption.Invalid, book.Redeem(before.Value, "app", null));
        Assert.AreEqual("refresh-1", after.Id);
    }

    [TestMethod]
    public void SnapshotAndRestore_ALiveRefreshToken_RedeemsOnceWithWhatRemainsOfItsLifetimeAndHoldsNoValue()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2RefreshTokenBook(clock, new SequentialProviderRandom(), lifetimeSeconds: 100);
        var issued = book.Issue("app", "alice", "read");
        clock.Advance(TimeSpan.FromSeconds(30));

        var snapshot = book.Snapshot();
        book.Reset();
        book.Restore(snapshot);

        var record = snapshot.RefreshTokens.Single();
        Assert.AreEqual(70, record.RemainingSeconds);
        Assert.AreEqual("refresh-1", record.Id);
        Assert.AreEqual("app", record.ClientId);
        Assert.DoesNotContain(issued.Value, record.ValueSha256);
        Assert.AreEqual(new OAuth2RefreshRedemption(OAuth2RefreshOutcome.Redeemed, "alice", "read"), book.Redeem(issued.Value, "app", null));
        Assert.AreSame(OAuth2RefreshRedemption.Invalid, book.Redeem(issued.Value, "app", null));
        Assert.AreEqual("refresh-2", book.Issue("app", "alice", null).Id);
    }

    [TestMethod]
    public void SnapshotAndRestore_ASpentRevokedAndExpiredRefreshToken_StayRefused()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2RefreshTokenBook(clock, new SequentialProviderRandom(), lifetimeSeconds: 100);
        var spent = book.Issue("app", "alice", null);
        var revoked = book.Issue("app", "alice", null);
        var expired = book.Issue("app", "alice", null);
        book.Redeem(spent.Value, "app", null);
        book.Revoke(revoked.Id);
        clock.Advance(TimeSpan.FromSeconds(200));

        var snapshot = book.Snapshot();
        book.Reset();
        book.Restore(snapshot);

        CollectionAssert.AreEqual(new[] { 0, 0, 0 }, snapshot.RefreshTokens.Select(record => record.RemainingSeconds).ToArray());
        Assert.AreSame(OAuth2RefreshRedemption.Invalid, book.Redeem(spent.Value, "app", null));
        Assert.AreSame(OAuth2RefreshRedemption.Invalid, book.Redeem(revoked.Value, "app", null));
        Assert.AreSame(OAuth2RefreshRedemption.Invalid, book.Redeem(expired.Value, "app", null));
    }

    [TestMethod]
    public void Snapshot_MoreThanNineRefreshTokens_ListsThemInIssueOrder()
    {
        var book = new OAuth2RefreshTokenBook(new ManualTimeProvider(Start), new SequentialProviderRandom());
        for (var count = 0; count < 11; count++)
        {
            book.Issue("app", "alice", null);
        }

        var ids = book.Snapshot().RefreshTokens.Select(record => record.Id).ToArray();

        Assert.AreEqual("refresh-9", ids[8]);
        Assert.AreEqual("refresh-11", ids[10]);
    }

    [TestMethod]
    public void SeededRandom_TheRefreshTokenStream_IsRepeatableAndNotTheAccessTokenStream()
    {
        var first = new SeededProviderRandom(5).NextBytes(ProviderRandomKind.RefreshToken, 32);
        var again = new SeededProviderRandom(5).NextBytes(ProviderRandomKind.RefreshToken, 32);
        var access = new SeededProviderRandom(5).NextBytes(ProviderRandomKind.AccessToken, 32);

        CollectionAssert.AreEqual(first, again);
        CollectionAssert.AreNotEqual(first, access);
    }
}
