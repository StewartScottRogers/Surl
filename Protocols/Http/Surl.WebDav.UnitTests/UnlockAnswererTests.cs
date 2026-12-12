using System.Xml.Linq;
using Surl.Content;

namespace Surl.WebDav;

[TestClass]
public sealed class UnlockAnswererTests
{
    private static readonly XNamespace Dav = "DAV:";

    private static async Task<(WebDavState State, ManualTimeProvider Clock, ContentStore Store, string Token)> LockedAsync(string path, string? account = "alice")
    {
        (WebDavState state, ManualTimeProvider clock) = LockTestKit.NewState();
        ContentStore store = LockTestKit.Uploads();
        ContentCaller caller = account is null ? WebDavTestContent.Caller : ContentCaller.ForAccount(account, "http");
        WebDavAnswer made = await new LockAnswerer(store, state)
            .AnswerAsync(LockTestKit.Request(path, LockTestKit.ExclusiveBody, caller: caller), CancellationToken.None);
        return (state, clock, store, LockTestKit.TokenOf(made));
    }

    private static WebDavAnswer Unlock(ContentStore store, WebDavState state, string path, string? field, ContentCaller? caller = null) =>
        new UnlockAnswerer(store, state).Answer(LockTestKit.Request(path, lockToken: field, caller: caller));

    [TestMethod]
    public void ArgumentsAreChecked()
    {
        WebDavState state = LockTestKit.NewState().State;

        Assert.ThrowsExactly<ArgumentNullException>(() => new UnlockAnswerer(null!, state));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnlockAnswerer(LockTestKit.Uploads(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnlockAnswerer(LockTestKit.Uploads(), state).Answer(null!));
    }

    [TestMethod]
    public async Task Answer_WithTheToken_Is204AndTheLockIsGone()
    {
        (WebDavState state, _, ContentStore store, string token) = await LockedAsync("/readme.txt");

        WebDavAnswer answer = Unlock(store, state, "/readme.txt", " <" + token + "> ");

        Assert.AreEqual(204, answer.StatusCode);
        Assert.IsEmpty(answer.Body);
        Assert.IsEmpty(state.Locks.All());
    }

    [TestMethod]
    public async Task Answer_WithAWrongToken_Is409WithLockTokenMatchesRequestUri()
    {
        (WebDavState state, _, ContentStore store, _) = await LockedAsync("/readme.txt");

        WebDavAnswer answer = Unlock(store, state, "/readme.txt", "<urn:uuid:00000000-0000-4000-8000-000000000000>");

        Assert.AreEqual(409, answer.StatusCode);
        Assert.AreEqual("application/xml; charset=utf-8", WebDavTestContent.FieldOf(answer, "Content-Type"));
        Assert.IsNotNull(WebDavTestContent.Parse(answer).Root!.Element(Dav + "lock-token-matches-request-uri"));
        Assert.AreEqual(1, state.Locks.All().Count);
    }

    [TestMethod]
    public async Task Answer_TheTokenOfALockElsewhere_Is409()
    {
        (WebDavState state, _, ContentStore store, string token) = await LockedAsync("/readme.txt");

        Assert.AreEqual(409, Unlock(store, state, "/a b.txt", "<" + token + ">").StatusCode);
    }

    [TestMethod]
    public async Task Answer_AnotherAccountsLock_Is403AndAnonymousIsAnotherAccount()
    {
        (WebDavState state, _, ContentStore store, string token) = await LockedAsync("/readme.txt");

        WebDavAnswer bob = Unlock(store, state, "/readme.txt", "<" + token + ">", ContentCaller.ForAccount("bob", "http"));
        WebDavAnswer anonymous = Unlock(store, state, "/readme.txt", "<" + token + ">", WebDavTestContent.Caller);

        Assert.AreEqual(403, bob.StatusCode);
        Assert.AreEqual(403, anonymous.StatusCode);
        Assert.AreEqual(1, state.Locks.All().Count);
    }

    [TestMethod]
    public async Task Answer_ADeepLockIsReleasedFromAMember()
    {
        (WebDavState state, _, ContentStore store, string token) = await LockedAsync("/docs");

        Assert.AreEqual(204, Unlock(store, state, "/docs/note.md", "<" + token + ">").StatusCode);
    }

    [TestMethod]
    public async Task Answer_AnExpiredLock_Is409()
    {
        (WebDavState state, ManualTimeProvider clock, ContentStore store, string token) = await LockedAsync("/readme.txt");
        clock.Advance(TimeSpan.FromHours(2));

        Assert.AreEqual(409, Unlock(store, state, "/readme.txt", "<" + token + ">").StatusCode);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("urn:uuid:no-brackets")]
    [DataRow("<>")]
    [DataRow("<open")]
    public async Task Answer_AMissingOrMalformedLockTokenField_Is400(string? field)
    {
        (WebDavState state, _, ContentStore store, _) = await LockedAsync("/readme.txt");

        Assert.AreEqual(400, Unlock(store, state, "/readme.txt", field).StatusCode);
    }

    [TestMethod]
    public async Task Answer_ARefusedPath_IsRefused()
    {
        (WebDavState state, _, ContentStore store, string token) = await LockedAsync("/readme.txt");

        Assert.AreEqual(403, Unlock(store, state, "/%2e%2e/x", "<" + token + ">").StatusCode);
    }
}
