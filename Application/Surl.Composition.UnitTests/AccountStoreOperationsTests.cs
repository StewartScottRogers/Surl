using Surl.Authentication;
using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The accounts' and proxy accounts' operations (ADR-0200 decision 5, BL-2504), run by name through
/// <see cref="ComposedStores.RunOperationAsync"/> and compared with the typed members. No network.
/// </summary>
[TestClass]
public sealed class AccountStoreOperationsTests
{
    private const string Secret = "hunter2-secret";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_BothAccountStores_DescribeTheFourOperationsAndNoProxyStoreWithoutProxyAccounts()
    {
        await using var proxied = await ComposeAsync("-u", "alice:pw", "-U", "bob:pw", "http://127.0.0.1:0");
        await using var plain = await ComposeAsync("-u", "alice:pw", "http://127.0.0.1:0");

        var described = proxied.Stores.DescribeStores().Where(store => store.Store == StoreName.Accounts || store.Store == StoreName.ProxyAccounts).ToList();

        Assert.HasCount(2, described);
        foreach (var store in described)
        {
            CollectionAssert.AreEqual(
                new[] { "add_account", "set_password", "remove_account", "list_accounts" },
                store.Operations.Select(operation => operation.Name).ToArray());
        }

        Assert.IsFalse(plain.Stores.DescribeStores().Any(store => store.Store == StoreName.ProxyAccounts));
    }

    [TestMethod]
    public async Task AddAccount_Operation_GivesTheSameEventsAndMailAsTheTypedMember()
    {
        await using var viaOperation = await ComposeAsync("-u", "alice:pw", "http://127.0.0.1:0");
        await using var viaMember = await ComposeAsync("-u", "alice:pw", "http://127.0.0.1:0");
        await using var operationEvents = viaOperation.Events.Subscribe(new SurlEventSubscriptionOptions());
        await using var memberEvents = viaMember.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(viaOperation.Stores, StoreName.Accounts, "add_account", new RecordingWriter(), ("user_name", "task-1"), ("password", "pw"));
        viaMember.Stores.AddAccount(new Account("task-1", "pw"));

        CollectionAssert.AreEqual(Changes(memberEvents), Changes(operationEvents));
        Assert.AreEqual("INBOX", viaOperation.Stores.ListMailboxes("task-1").Value!.Single().Name);
        CollectionAssert.AreEqual(
            viaMember.Stores.Accounts.UserNames.ToArray(),
            viaOperation.Stores.Accounts.UserNames.ToArray());
    }

    [TestMethod]
    public async Task AddAccount_OperationWithSchemes_RestrictsTheAccount()
    {
        await using var serving = await ComposeAsync("-u", "alice:pw", "http://127.0.0.1:0");

        await RunAsync(serving.Stores, StoreName.Accounts, "add_account", new RecordingWriter(), ("user_name", "bot"), ("password", "pw"), ("schemes", " ftp , sftp,,"));

        Assert.IsTrue(serving.Stores.Accounts.ForScheme("ftp").UserNames.Contains("bot"));
        Assert.IsFalse(serving.Stores.Accounts.ForScheme("imap").UserNames.Contains("bot"));
    }

    [TestMethod]
    [DataRow("accounts")]
    [DataRow("proxy-accounts")]
    public async Task AccountOperations_EachStore_MatchTheTypedMembers(string store)
    {
        await using var serving = await ComposeAsync("-u", "alice:pw", "-U", "bob:pw", "http://127.0.0.1:0");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var name = store == "accounts" ? StoreName.Accounts : StoreName.ProxyAccounts;
        var kind = store == "accounts" ? StoreKind.Accounts : StoreKind.ProxyAccounts;
        var writer = new RecordingWriter();

        await RunAsync(serving.Stores, name, "add_account", writer, ("user_name", "carol"), ("password", "pw"));
        await RunAsync(serving.Stores, name, "set_password", writer, ("user_name", "carol"), ("password", "other"));
        await RunAsync(serving.Stores, name, "set_password", writer, ("user_name", "nobody"), ("password", "other"));
        await RunAsync(serving.Stores, name, "remove_account", writer, ("user_name", "carol"));
        await RunAsync(serving.Stores, name, "remove_account", writer, ("user_name", "carol"));

        CollectionAssert.AreEqual(
            new[] { "changed=True", "changed=False", "removed=True", "removed=False" },
            writer.Lines.ToArray());
        var changes = Drain(subscription).OfType<StoreChangedEvent>().Where(change => change.Store == kind).Select(change => (change.Change, change.Name)).ToArray();
        CollectionAssert.AreEqual(
            new (StoreChangeName, string)[]
            {
                (StoreChange.AccountAdded, "carol"),
                (StoreChange.AccountRemoved, "carol"),
                (StoreChange.AccountAdded, "carol"),
                (StoreChange.AccountRemoved, "carol"),
            },
            changes);
    }

    [TestMethod]
    [DataRow("accounts")]
    [DataRow("proxy-accounts")]
    public async Task AccountOperations_ABookRefusal_IsTheStoresOwnRefusalAndChangesNothing(string store)
    {
        await using var serving = await ComposeAsync("-u", "alice:pw", "-U", "bob:pw", "http://127.0.0.1:0");
        var name = store == "accounts" ? StoreName.Accounts : StoreName.ProxyAccounts;
        var existing = store == "accounts" ? "alice" : "bob";

        await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving.Stores, name, "add_account", new RecordingWriter(), ("user_name", existing), ("password", "pw")));
        await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving.Stores, name, "set_password", new RecordingWriter(), ("user_name", existing), ("password", string.Empty)));
    }

    [TestMethod]
    [DataRow("accounts", "alice")]
    [DataRow("proxy-accounts", "bob")]
    public async Task ListAccounts_EachStore_NamesTheAccountsAndNeverAPassword(string store, string expected)
    {
        await using var serving = await ComposeAsync("-u", $"alice:{Secret}", "-U", $"bob:{Secret}", "http://127.0.0.1:0");
        var name = store == "accounts" ? StoreName.Accounts : StoreName.ProxyAccounts;
        var writer = new RecordingWriter();

        await RunAsync(serving.Stores, name, "list_accounts", writer);

        CollectionAssert.AreEqual(new[] { "accounts", $"user_name={expected}" }, writer.Lines.ToArray());
        Assert.IsFalse(writer.Lines.Any(line => line.Contains(Secret, StringComparison.Ordinal)));
        Assert.IsFalse(writer.ByteMembers.Any());
    }

    [TestMethod]
    public async Task AccountStores_Declarations_FollowTheBuiltInSequenceAndAreNeverPersisted()
    {
        await using var serving = await ComposeAsync("-u", "alice:pw", "-U", "bob:pw", "http://127.0.0.1:0");
        var accounts = serving.Stores.RegisteredStores.OfType<AccountStoreRegistration>().Single();
        var proxy = serving.Stores.RegisteredStores.OfType<ProxyAccountStoreRegistration>().Single();
        var plain = new ComposedStoreRegistration(StoreName.Content, _ => Task.CompletedTask, (_, _) => throw new NotSupportedException());

        foreach (ISurlStore store in new ISurlStore[] { accounts, proxy, plain })
        {
            CollectionAssert.AreEqual(BuiltInStoreOrder.Before(store.Name).ToArray(), store.Dependencies.ToArray());
            Assert.IsEmpty(store.LoadsAfter);
            Assert.IsEmpty(store.Agreements);
            Assert.IsNull(store.FolderName);
            await store.LoadAsync(null!, TestContext.CancellationToken);
            await store.SaveAsync(null!, TestContext.CancellationToken);
        }

        Assert.IsTrue(accounts.HasAccounts);
        Assert.IsTrue(proxy.HasAccounts);
        Assert.AreSame(serving.Stores.Accounts, accounts.Book);
    }

    [TestMethod]
    [DataRow("accounts", "add_account", "bob", "", "A password may not be empty.")]
    [DataRow("accounts", "add_account", "b:ob", "pw", "A user name may not hold ':'.")]
    [DataRow("accounts", "set_password", "alice", "", "A password may not be empty.")]
    [DataRow("proxy-accounts", "add_account", "carl", "", "A password may not be empty.")]
    [DataRow("proxy-accounts", "add_account", "c:arl", "pw", "A user name may not hold ':'.")]
    [DataRow("proxy-accounts", "set_password", "bob", "", "A password may not be empty.")]
    public async Task AccountOperations_AnEmptyPasswordOrAColonInTheName_IsRefusedAndChangesNothing(
        string store, string operation, string userName, string password, string reason)
    {
        await using var serving = await ComposeAsync("-u", "alice:pw", "-U", "bob:pw", "http://127.0.0.1:0");
        var name = store == "accounts" ? StoreName.Accounts : StoreName.ProxyAccounts;
        var before = await ListAsync(serving, name);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving.Stores, name, operation, new RecordingWriter(), ("user_name", userName), ("password", password)));

        Assert.AreEqual(reason, refusal.Message);
        CollectionAssert.AreEqual(before, await ListAsync(serving, name));
    }

    private async Task<string[]> ListAsync(ComposedServing serving, StoreName store)
    {
        var writer = new RecordingWriter();
        await RunAsync(serving.Stores, store, "list_accounts", writer);

        return [.. writer.Lines];
    }

    private static Task RunAsync(ComposedStores stores, StoreName store, string operation, RecordingWriter writer, params (string Name, string? Value)[] arguments)
    {
        var values = new Dictionary<string, StoreArgumentValue>();
        foreach (var (argumentName, value) in arguments)
        {
            values[argumentName] = StoreArgumentValue.Text(value ?? string.Empty);
        }

        return stores.RunOperationAsync(store, operation, values, writer, CancellationToken.None);
    }

    private static string[] Changes(SurlEventSubscription subscription) =>
        [.. Drain(subscription).OfType<StoreChangedEvent>().Select(change => $"{change.Store}:{change.Change}:{change.Name}")];

    private static List<SurlEvent> Drain(SurlEventSubscription subscription)
    {
        List<SurlEvent> events = [];
        while (subscription.TryRead(out var next))
        {
            events.Add(next!);
        }

        return events;
    }

    private async Task<ComposedServing> ComposeAsync(params string[] arguments)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(arguments).CommandLine ?? throw new AssertFailedException("The command line was refused."),
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);

        return start.Serving!;
    }

    private sealed class RecordingWriter : IStoreResultWriter
    {
        public List<string> Lines { get; } = [];

        public List<byte[]> ByteMembers { get; } = [];

        public void Text(string name, string? value) => Lines.Add($"{name}={value}");

        public void Number(string name, long value) => Lines.Add($"{name}={value}");

        public void Flag(string name, bool value) => Lines.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => ByteMembers.Add(value.ToArray());

        public void BeginList(string name) => Lines.Add(name);

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }
    }
}
