namespace Surl.OpenIdProvider;

[TestClass]
public sealed class OAuth2TokenBookTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Issue_DrawsTheValueFromTheInjectedRandomAsBase64Url()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());

        var token = book.Issue("app", "app", "read", 3600);

        Assert.AreEqual(FixedProviderRandom.FirstThirtyTwoBytesBase64Url, token.Value);
        Assert.AreEqual(43, token.Value.Length);
        Assert.AreEqual("token-1", token.Id);
        Assert.AreEqual("app", token.ClientId);
        Assert.AreEqual("read", token.Scope);
        Assert.AreEqual(3600, token.ExpiresInSeconds);
    }

    [TestMethod]
    public void Check_NeverIssuedValue_IsUnknown()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());

        Assert.AreEqual(OAuth2TokenState.Unknown, book.Check("nothing"));
    }

    [TestMethod]
    public void Check_BeforeTheLifetimeEnds_IsLive()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var token = book.Issue("app", "app", null, 60);

        clock.Advance(TimeSpan.FromSeconds(59));

        Assert.AreEqual(OAuth2TokenState.Live, book.Check(token.Value));
    }

    [TestMethod]
    public void Check_WhenTheClockReachesTheLifetime_IsExpired()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var token = book.Issue("app", "app", null, 60);

        clock.Advance(TimeSpan.FromSeconds(60));

        Assert.AreEqual(OAuth2TokenState.Expired, book.Check(token.Value));
    }

    [TestMethod]
    public void Revoke_KnownId_MakesTheTokenRevoked()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        var token = book.Issue("app", "app", null, 60);

        var revoked = book.Revoke(token.Id);

        Assert.IsTrue(revoked);
        Assert.AreEqual(OAuth2TokenState.Revoked, book.Check(token.Value));
    }

    [TestMethod]
    public void Revoke_UnknownId_IsFalse()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());

        Assert.IsFalse(book.Revoke("token-9"));
    }

    [TestMethod]
    public void Seed_ChosenValue_IsLiveAndAReplacementKeepsTheNewLifetime()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2TokenBook(clock, new FixedProviderRandom());
        book.Seed("known-token", "app", "alice", null, 10);

        book.Seed("known-token", "app", "alice", null, 100);
        clock.Advance(TimeSpan.FromSeconds(50));

        Assert.AreEqual(OAuth2TokenState.Live, book.Check("known-token"));
    }

    [TestMethod]
    public void Reset_DropsEveryTokenAndNumbersIdsAgain()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        var token = book.Issue("app", "app", null, 60);

        book.Reset();

        Assert.AreEqual(OAuth2TokenState.Unknown, book.Check(token.Value));
        Assert.AreEqual("token-1", book.Issue("app", "app", null, 60).Id);
    }

    [TestMethod]
    public void Snapshot_HoldsOnlyTheHashOfAValueAndWhatRemainsOfTheLifetime()
    {
        var clock = new ManualTimeProvider(Start);
        var book = new OAuth2TokenBook(clock, new FixedProviderRandom());
        var live = book.Seed("live-value", "app", "alice", "read", 100);
        var gone = book.Seed("gone-value", "app", "bob", null, 10);
        book.Revoke(live.Id);
        clock.Advance(TimeSpan.FromSeconds(30));

        var snapshot = book.Snapshot();

        Assert.AreEqual(2, snapshot.IssuedCount);
        Assert.HasCount(2, snapshot.Tokens);
        Assert.AreEqual(70, snapshot.Tokens[0].RemainingSeconds);
        Assert.IsTrue(snapshot.Tokens[0].IsRevoked);
        Assert.AreEqual("read", snapshot.Tokens[0].Scope);
        Assert.AreEqual(0, snapshot.Tokens[1].RemainingSeconds);
        Assert.AreEqual(gone.Id, snapshot.Tokens[1].Id);
        Assert.AreEqual(64, snapshot.Tokens[0].ValueSha256.Length);
        Assert.DoesNotContain("live-value", snapshot.Tokens[0].ValueSha256);
    }

    [TestMethod]
    public void Restore_ASnapshotInALaterRun_IsLiveForWhatRemained()
    {
        var firstClock = new ManualTimeProvider(Start);
        var first = new OAuth2TokenBook(firstClock, new FixedProviderRandom());
        first.Seed("live-value", "app", "alice", null, 100);
        first.Seed("revoked-value", "app", "alice", null, 100);
        first.Revoke("token-2");
        first.Seed("expired-value", "app", "alice", null, 5);
        firstClock.Advance(TimeSpan.FromSeconds(40));
        var snapshot = first.Snapshot();
        var secondClock = new ManualTimeProvider(Start.AddDays(30));
        var second = new OAuth2TokenBook(secondClock, new FixedProviderRandom());
        second.Seed("stale-value", "app", "alice", null, 100);

        second.Restore(snapshot);
        secondClock.Advance(TimeSpan.FromSeconds(59));

        Assert.AreEqual(OAuth2TokenState.Live, second.Check("live-value"));
        Assert.AreEqual(OAuth2TokenState.Revoked, second.Check("revoked-value"));
        Assert.AreEqual(OAuth2TokenState.Expired, second.Check("expired-value"));
        Assert.AreEqual(OAuth2TokenState.Unknown, second.Check("stale-value"));
        Assert.AreEqual("token-4", second.Issue("app", "app", null, 1).Id);
        secondClock.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual(OAuth2TokenState.Expired, second.Check("live-value"));
    }

    [TestMethod]
    public void Issue_TwoBooksWithTheSameSeed_IssueTheSameTokens()
    {
        var first = new OAuth2TokenBook(new ManualTimeProvider(Start), new SeededProviderRandom(2026));
        var second = new OAuth2TokenBook(new ManualTimeProvider(Start), new SeededProviderRandom(2026));

        var firstTokens = new[] { first.Issue("app", "app", null, 60).Value, first.Issue("app", "app", null, 60).Value };
        var secondTokens = new[] { second.Issue("app", "app", null, 60).Value, second.Issue("app", "app", null, 60).Value };

        CollectionAssert.AreEqual(firstTokens, secondTokens);
        Assert.AreNotEqual(firstTokens[0], firstTokens[1]);
    }

    [TestMethod]
    public void Issue_BooksWithOtherSeeds_IssueOtherTokens()
    {
        var first = new OAuth2TokenBook(new ManualTimeProvider(Start), new SeededProviderRandom(1));
        var second = new OAuth2TokenBook(new ManualTimeProvider(Start), new SeededProviderRandom(2));

        Assert.AreNotEqual(first.Issue("app", "app", null, 60).Value, second.Issue("app", "app", null, 60).Value);
    }
}
