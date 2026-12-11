namespace Surl.OpenIdProvider;

/// <summary>
/// RFC 8628 sections 3.2, 3.4, 3.5 and 6.1 as the book of device codes keeps them, on a clock a test moves.
/// </summary>
[TestClass]
public sealed class OAuth2DeviceCodeBookTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(OAuth2DeviceCodeBook.InitialIntervalSeconds);

    [TestMethod]
    public void Issue_AnyRequest_GivesTheSection32MembersWithAUserCodeFromTheSection61Set()
    {
        var book = NewBook(out _);

        var issued = book.Issue("app", "read");

        Assert.AreEqual(43, issued.DeviceCode.Length);
        Assert.AreEqual(OAuth2DeviceCodeBook.DeviceCodeLifetimeSeconds, issued.ExpiresInSeconds);
        Assert.AreEqual(OAuth2DeviceCodeBook.InitialIntervalSeconds, issued.IntervalSeconds);
        Assert.AreEqual("BCDF-GHJK", issued.UserCode);
        Assert.AreEqual(9, issued.UserCode.Length);
        Assert.IsTrue(issued.UserCode.Where(character => character != '-').All(character => OAuth2DeviceCodeBook.UserCodeAlphabet.Contains(character, StringComparison.Ordinal)));
        Assert.DoesNotContain("A", OAuth2DeviceCodeBook.UserCodeAlphabet);
        Assert.AreEqual(20, OAuth2DeviceCodeBook.UserCodeAlphabet.Length);
    }

    [TestMethod]
    public void Issue_ACollidingUserCode_IsDrawnAgain()
    {
        var book = new OAuth2DeviceCodeBook(new ManualTimeProvider(DeviceFlowHarness.Start), new SequentialProviderRandom(drawsPerValue: 2));
        var first = book.Issue("app", null);

        var second = book.Issue("app", null);

        Assert.AreNotEqual(first.UserCode, second.UserCode);
        Assert.AreEqual(2, book.List().Count);
    }

    [TestMethod]
    public void Poll_BeforeApproval_IsPendingAndAPollFasterThanTheIntervalIsSlowDown()
    {
        var book = NewBook(out var clock);
        var issued = book.Issue("app", null);

        var first = book.Poll(issued.DeviceCode, "app");
        clock.Advance(TimeSpan.FromSeconds(1));
        var tooFast = book.Poll(issued.DeviceCode, "app");
        clock.Advance(Interval);
        var stillTooFast = book.Poll(issued.DeviceCode, "app");
        clock.Advance(TimeSpan.FromSeconds(OAuth2DeviceCodeBook.InitialIntervalSeconds + (2 * OAuth2DeviceCodeBook.SlowDownStepSeconds)));
        var slowEnough = book.Poll(issued.DeviceCode, "app");

        Assert.AreEqual(OAuth2DevicePollOutcome.Pending, first.Outcome);
        Assert.AreEqual(OAuth2DevicePollOutcome.SlowDown, tooFast.Outcome);
        Assert.AreEqual(OAuth2DevicePollOutcome.SlowDown, stillTooFast.Outcome);
        Assert.AreEqual(OAuth2DevicePollOutcome.Pending, slowEnough.Outcome);
    }

    [TestMethod]
    public void Poll_AfterTheLifetimeOnTheInjectedClock_IsExpired()
    {
        var book = NewBook(out var clock);
        var issued = book.Issue("app", null);

        clock.Advance(TimeSpan.FromSeconds(OAuth2DeviceCodeBook.DeviceCodeLifetimeSeconds));
        var poll = book.Poll(issued.DeviceCode, "app");

        Assert.AreEqual(OAuth2DevicePollOutcome.Expired, poll.Outcome);
        Assert.AreEqual(OAuth2DeviceCodeState.Expired, book.List()[0].State);
    }

    [TestMethod]
    public void Poll_ACodeThatIsUnknownOrBelongsToAnotherClient_IsUnknown()
    {
        var book = NewBook(out _);
        var issued = book.Issue("app", null);

        Assert.AreEqual(OAuth2DevicePollOutcome.Unknown, book.Poll("not-a-code", "app").Outcome);
        Assert.AreEqual(OAuth2DevicePollOutcome.Unknown, book.Poll(issued.DeviceCode, "other").Outcome);
    }

    [TestMethod]
    public void Decide_Approve_GivesTheNextPollItsTokensOnceAndTheSubjectDefaultsToTheClient()
    {
        var book = NewBook(out var clock);
        var issued = book.Issue("app", "read");

        var outcome = book.Decide("bcdf ghjk", approve: true, subject: null);
        clock.Advance(TimeSpan.FromSeconds(1));
        var approved = book.Poll(issued.DeviceCode, "app");
        var again = book.Poll(issued.DeviceCode, "app");

        Assert.AreEqual(OAuth2DeviceDecisionOutcome.Recorded, outcome);
        Assert.AreEqual(OAuth2DevicePollOutcome.Approved, approved.Outcome);
        Assert.AreEqual("app", approved.Subject);
        Assert.AreEqual("read", approved.Scope);
        Assert.AreEqual(DeviceFlowHarness.Start.AddSeconds(0), approved.ApprovedAt);
        Assert.AreEqual(OAuth2DevicePollOutcome.Unknown, again.Outcome);
        Assert.AreEqual(OAuth2DeviceCodeState.Used, book.List()[0].State);
    }

    [TestMethod]
    public void Decide_ApproveAsAnAccount_GivesThatAccountTheTokens()
    {
        var book = NewBook(out _);
        var issued = book.Issue("app", null);

        book.Decide(issued.UserCode, approve: true, subject: "alice");

        Assert.AreEqual("alice", book.Poll(issued.DeviceCode, "app").Subject);
    }

    [TestMethod]
    public void Decide_Deny_GivesTheNextPollAccessDeniedEveryTime()
    {
        var book = NewBook(out _);
        var issued = book.Issue("app", null);

        book.Decide(issued.UserCode, approve: false, subject: "alice");

        Assert.AreEqual(OAuth2DevicePollOutcome.Denied, book.Poll(issued.DeviceCode, "app").Outcome);
        Assert.AreEqual(OAuth2DevicePollOutcome.Denied, book.Poll(issued.DeviceCode, "app").Outcome);
        Assert.IsNull(book.List()[0].Subject);
    }

    [TestMethod]
    public void Decide_UnknownOrAlreadyDecidedOrExpired_IsNotRecorded()
    {
        var book = NewBook(out var clock);
        var decided = book.Issue("app", null);
        var expiring = book.Issue("app", null);
        book.Decide(decided.UserCode, approve: true, subject: null);
        clock.Advance(TimeSpan.FromSeconds(OAuth2DeviceCodeBook.DeviceCodeLifetimeSeconds));

        Assert.AreEqual(OAuth2DeviceDecisionOutcome.UnknownUserCode, book.Decide("ZZZZ-ZZZZ", approve: true, subject: null));
        Assert.AreEqual(OAuth2DeviceDecisionOutcome.NotPending, book.Decide(decided.UserCode, approve: false, subject: null));
        Assert.AreEqual(OAuth2DeviceDecisionOutcome.NotPending, book.Decide(expiring.UserCode, approve: true, subject: null));
        Assert.AreEqual(OAuth2DeviceCodeState.Expired, book.List()[0].State);
    }

    [TestMethod]
    public void Changed_IssueDecideAndCollect_NameTheUserCodeAndNeverADeviceCode()
    {
        var book = NewBook(out _);
        List<OAuth2BookChange> changes = [];
        book.Changed += changes.Add;

        var issued = book.Issue("app", null);
        book.Decide(issued.UserCode, approve: true, subject: null);
        book.Poll(issued.DeviceCode, "app");
        book.Poll(issued.DeviceCode, "app");

        Assert.HasCount(3, changes);
        Assert.IsTrue(changes.All(change => change is { Kind: OAuth2BookChangeKind.Written, Name: "device/BCDF-GHJK" }));
        Assert.IsFalse(changes.Any(change => change.Name.Contains(issued.DeviceCode, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ChangedAndReset_WithNoListener_DoNotFailAndResetDropsEveryCode()
    {
        var book = NewBook(out _);
        var issued = book.Issue("app", null);

        book.Decide(issued.UserCode, approve: true, subject: null);
        book.Poll(issued.DeviceCode, "app");
        book.Reset();

        Assert.IsEmpty(book.List());
        Assert.AreEqual(OAuth2DevicePollOutcome.Unknown, book.Poll(issued.DeviceCode, "app").Outcome);
    }

    [TestMethod]
    public void List_ShowsUserCodesInTheOrderIssuedAndNeverADeviceCode()
    {
        var book = NewBook(out _);
        var first = book.Issue("app", "read");
        var second = book.Issue("pub", null);

        var listed = book.List();

        CollectionAssert.AreEqual(new[] { first.UserCode, second.UserCode }, listed.Select(code => code.UserCode).ToArray());
        CollectionAssert.AreEqual(new[] { "app", "pub" }, listed.Select(code => code.ClientId).ToArray());
        Assert.AreEqual("read", listed[0].Scope);
        Assert.IsTrue(listed.All(code => code.State == OAuth2DeviceCodeState.Pending));
    }

    private static OAuth2DeviceCodeBook NewBook(out ManualTimeProvider clock)
    {
        clock = new ManualTimeProvider(DeviceFlowHarness.Start);

        return new OAuth2DeviceCodeBook(clock, new SequentialProviderRandom());
    }
}
