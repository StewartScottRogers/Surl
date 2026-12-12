namespace Surl.OpenIdProvider;

/// <summary>
/// What the <c>oauth2</c> store calls on the two books (ADR-0211, decision 6): remove, list, reset to the clients given at
/// start, snapshot and restore, and the changes each book reports, none of which carries a secret or a token value.
/// </summary>
[TestClass]
public sealed class OAuth2BookControlTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void Add_ANewClient_ReportsWrittenNamingTheClientOnly()
    {
        var book = new OAuth2ClientBook();
        List<OAuth2BookChange> changes = [];
        book.Changed += changes.Add;

        book.Add("app", "s3cret");
        book.Add("app", "other");

        CollectionAssert.AreEqual(new[] { new OAuth2BookChange(OAuth2BookChangeKind.Written, "client/app") }, changes);
    }

    [TestMethod]
    public void Add_WithNoWatcher_StillAdds()
    {
        var book = new OAuth2ClientBook();

        Assert.IsTrue(book.Add("app", "s3cret"));
        Assert.IsTrue(book.Remove("app"));
    }

    [TestMethod]
    public void Remove_AHeldClient_StopsItAuthenticatingAndReportsDeleted()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");
        List<OAuth2BookChange> changes = [];
        book.Changed += changes.Add;

        var removed = book.Remove("app");
        var removedAgain = book.Remove("app");

        Assert.IsTrue(removed);
        Assert.IsFalse(removedAgain);
        Assert.IsFalse(book.Authenticate("app", "s3cret"));
        CollectionAssert.AreEqual(new[] { new OAuth2BookChange(OAuth2BookChangeKind.Deleted, "client/app") }, changes);
    }

    [TestMethod]
    public void Ids_ListsTheClientsInOrdinalOrder()
    {
        var book = new OAuth2ClientBook();
        book.Add("b", "1");
        book.Add("a", "1");

        CollectionAssert.AreEqual(new[] { "a", "b" }, book.Ids().ToArray());
    }

    [TestMethod]
    public void Reset_GoesBackToTheClientsKeptAsStarted()
    {
        var book = new OAuth2ClientBook();
        book.Add("kept", "k");
        book.KeepAsStarted();
        book.Add("added", "a");
        book.Remove("kept");

        book.Reset();

        CollectionAssert.AreEqual(new[] { "kept" }, book.Ids().ToArray());
        Assert.IsTrue(book.Authenticate("kept", "k"));
    }

    [TestMethod]
    public void SnapshotAndRestore_GiveBackTheClientsAndHoldNoSecret()
    {
        var book = new OAuth2ClientBook();
        book.Add("app", "s3cret");
        var snapshot = book.Snapshot();
        book.Remove("app");
        book.Add("later", "x");

        book.Restore(snapshot);

        CollectionAssert.AreEqual(new[] { "app" }, book.Ids().ToArray());
        Assert.IsTrue(book.Authenticate("app", "s3cret"));
        Assert.DoesNotContain("s3cret", snapshot.ToString());
        Assert.AreEqual(64, snapshot.Clients.Single().SecretSha256.Length);
        Assert.AreNotEqual("s3cret", snapshot.Clients.Single().SecretSha256);
    }

    [TestMethod]
    public void IssueAndRevoke_ReportTheClientAndTheTokenIdNeverTheValue()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());
        List<OAuth2BookChange> changes = [];
        book.Changed += changes.Add;

        var token = book.Issue("app", "app", null, 60);
        book.Revoke("token-1");
        book.Revoke("token-9");

        CollectionAssert.AreEqual(
            new[]
            {
                new OAuth2BookChange(OAuth2BookChangeKind.Written, "client/app/token/token-1"),
                new OAuth2BookChange(OAuth2BookChangeKind.Deleted, "client/app/token/token-1"),
            },
            changes);
        Assert.IsFalse(changes.Any(change => change.Name.Contains(token.Value, StringComparison.Ordinal)));
    }

    [TestMethod]
    public void IssueAndRevoke_WithNoWatcher_StillWork()
    {
        var book = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());

        book.Issue("app", "app", null, 60);

        Assert.IsTrue(book.Revoke("token-1"));
    }

    [TestMethod]
    public void Provider_ExposesTheBooksItWasBuiltOver()
    {
        var clients = new OAuth2ClientBook();
        var tokens = new OAuth2TokenBook(new ManualTimeProvider(Start), new FixedProviderRandom());

        var provider = new OpenIdProvider(new ClientCredentialsTokenEndpoint(clients, tokens, 60), tokens);

        Assert.AreSame(clients, provider.Clients);
        Assert.AreSame(tokens, provider.Tokens);
    }
}
