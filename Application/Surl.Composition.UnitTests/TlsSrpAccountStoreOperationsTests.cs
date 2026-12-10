using System.Text;
using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The TLS-SRP accounts' operations (ADR-0200 decision 5, BL-2505), run by name through
/// <see cref="ComposedStores.RunOperationAsync"/> and compared with the typed members. No network.
/// </summary>
[TestClass]
public sealed class TlsSrpAccountStoreOperationsTests
{
    private static readonly string[] SeededRunOptions =
        ["--tlsuser", "jsmith", "--tlspassword", "abc", "--allow-anonymous", "--random-seed", "7", "https://127.0.0.1:0"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_TlsSrpAccounts_NamesFourOperations()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);

        var described = serving.Stores.DescribeStores().Single(store => store.Store == StoreName.TlsSrpAccounts);

        CollectionAssert.AreEqual(
            new[] { "add_account", "set_password", "remove_account", "list_accounts" },
            described.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List },
            described.Operations.Select(operation => operation.Kind).ToArray());
    }

    [TestMethod]
    public async Task AddAccount_ByName_GivesTheSameVerifierAndEventsAsTheTypedMember()
    {
        await using var typed = await ComposeAsync(SeededRunOptions);
        await using var named = await ComposeAsync(SeededRunOptions);
        await using var typedEvents = typed.Events.Subscribe(new SurlEventSubscriptionOptions());
        await using var namedEvents = named.Events.Subscribe(new SurlEventSubscriptionOptions());

        typed.Stores.AddTlsSrpAccount("carol", "pw");
        await RunAsync(named, "add_account", Arguments("carol", "pw"), new RecordingWriter());

        Assert.AreEqual(EntryOf(typed, "carol"), EntryOf(named, "carol"));
        var typedChanges = Changes(typedEvents);
        CollectionAssert.AreEqual(new[] { "account_added carol" }, typedChanges);
        CollectionAssert.AreEqual(typedChanges, Changes(namedEvents));
    }

    [TestMethod]
    public async Task AddAccount_AnExistingName_IsRefusedAsTheStoresOwnRefusal()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);

        await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "add_account", Arguments("jsmith", "pw"), new RecordingWriter()));
    }

    [TestMethod]
    public async Task SetPassword_ByName_ChangesTheVerifierPublishesRemovedThenAddedAndSaysWhetherItChanged()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);
        await using var events = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var before = EntryOf(serving, "jsmith");
        var found = new RecordingWriter();
        var missing = new RecordingWriter();

        await RunAsync(serving, "set_password", Arguments("jsmith", "other"), found);
        await RunAsync(serving, "set_password", Arguments("nobody", "other"), missing);

        Assert.AreNotEqual(before, EntryOf(serving, "jsmith"));
        CollectionAssert.AreEqual(new[] { "account_removed jsmith", "account_added jsmith" }, Changes(events));
        CollectionAssert.AreEqual(new[] { "changed=True" }, found.Members);
        CollectionAssert.AreEqual(new[] { "changed=False" }, missing.Members);
    }

    [TestMethod]
    public async Task RemoveAccount_ByName_RemovesPublishesAndSaysWhetherItRemoved()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);
        await using var events = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        var first = new RecordingWriter();
        var second = new RecordingWriter();

        await RunAsync(serving, "remove_account", UserNameOnly("jsmith"), first);
        await RunAsync(serving, "remove_account", UserNameOnly("jsmith"), second);

        CollectionAssert.AreEqual(new[] { "account_removed jsmith" }, Changes(events));
        CollectionAssert.AreEqual(new[] { "removed=True" }, first.Members);
        CollectionAssert.AreEqual(new[] { "removed=False" }, second.Members);
    }

    [TestMethod]
    public async Task ListAccounts_HoldsNamesOnly_NoPasswordVerifierOrSalt()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);
        serving.Stores.AddTlsSrpAccount("carol", "hunter2-password");
        var entry = serving.Stores.TlsSrpAccounts!.TakeSnapshot().Entries.Single(candidate => candidate.UserName == "carol");
        var writer = new RecordingWriter();

        await RunAsync(serving, "list_accounts", new Dictionary<string, StoreArgumentValue>(), writer);

        CollectionAssert.AreEqual(
            new[] { "list accounts", "item", "user_name=carol", "end item", "item", "user_name=jsmith", "end item", "end list" },
            writer.Members);
        var everything = string.Join('\n', writer.Members);
        Assert.DoesNotContain("hunter2", everything);
        Assert.DoesNotContain(Convert.ToHexString(entry.Verifier), everything, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Convert.ToBase64String(entry.Salt), everything);
        Assert.IsTrue(writer.Members.All(member => !member.StartsWith("password", StringComparison.Ordinal) && !member.Contains("verifier", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ResetAndSnapshot_WithAnAddedAccount_ReturnAndRestoreThePublishedAccounts()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);
        await using var events = serving.Events.Subscribe(new SurlEventSubscriptionOptions());
        await RunAsync(serving, "add_account", Arguments("carol", "pw"), new RecordingWriter());
        var snapshot = await serving.Stores.TakeSnapshotAsync(StoreKind.TlsSrpAccounts, TestContext.CancellationToken);

        await serving.Stores.ResetAsync(StoreKind.TlsSrpAccounts, TestContext.CancellationToken);
        Assert.IsFalse(serving.Stores.RemoveTlsSrpAccount("carol"));
        await serving.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.IsTrue(serving.Stores.RemoveTlsSrpAccount("carol"));
        CollectionAssert.AreEqual(new[] { "account_added carol", "reset ", "restored " }, Changes(events).Take(3).ToArray());
    }

    [TestMethod]
    public async Task Declarations_TheStoreIsNeverPersistedAndFollowsTheBuiltInSequence()
    {
        await using var serving = await ComposeAsync(SeededRunOptions);
        var store = serving.Stores.RegisteredStores.Single(candidate => candidate.Name == StoreName.TlsSrpAccounts);

        CollectionAssert.AreEqual(BuiltInStoreOrder.Before(store.Name).ToArray(), store.Dependencies.ToArray());
        Assert.IsEmpty(store.LoadsAfter);
        Assert.IsNull(store.FolderName);
        await store.LoadAsync(null!, TestContext.CancellationToken);
        await store.SaveAsync(null!, TestContext.CancellationToken);
    }

    [TestMethod]
    public async Task TlsSrpAccounts_WithNoTlsSrpComposed_AreNone()
    {
        await using var serving = await ComposeAsync("--allow-anonymous", "http://127.0.0.1:0");

        Assert.IsNull(serving.Stores.TlsSrpAccounts);
    }

    [TestMethod]
    [DataRow("add_account", "carol", "", "A password may not be empty.")]
    [DataRow("add_account", "ca:rol", "pw", "A user name may not hold ':'.")]
    [DataRow("set_password", "jsmith", "", "A password may not be empty.")]
    public async Task Operations_AnEmptyPasswordOrAColonInTheName_IsRefusedAndChangesNothing(
        string operation, string userName, string password, string reason)
    {
        await using var serving = await ComposeAsync(SeededRunOptions);
        var before = EntryOf(serving, "jsmith");

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, operation, Arguments(userName, password), new RecordingWriter()));

        Assert.AreEqual(reason, refusal.Message);
        Assert.AreEqual(before, EntryOf(serving, "jsmith"));
        Assert.HasCount(1, serving.Stores.TlsSrpAccounts!.TakeSnapshot().Entries);
    }

    private static Dictionary<string, StoreArgumentValue> Arguments(string userName, string password) =>
        new() { ["user_name"] = StoreArgumentValue.Text(userName), ["password"] = StoreArgumentValue.Text(password) };

    private static Dictionary<string, StoreArgumentValue> UserNameOnly(string userName) =>
        new() { ["user_name"] = StoreArgumentValue.Text(userName) };

    private static string EntryOf(ComposedServing serving, string userName)
    {
        var entry = serving.Stores.TlsSrpAccounts!.TakeSnapshot().Entries.Single(candidate => candidate.UserName == userName);

        return Convert.ToHexString(entry.Salt) + ":" + Convert.ToHexString(entry.Verifier);
    }

    private static string[] Changes(SurlEventSubscription subscription)
    {
        List<string> changes = [];
        while (subscription.TryRead(out var next))
        {
            var change = (StoreChangedEvent)next!;
            changes.Add($"{change.Change} {change.Name}");
        }

        return [.. changes];
    }

    private Task RunAsync(ComposedServing serving, string operation, IReadOnlyDictionary<string, StoreArgumentValue> arguments, IStoreResultWriter writer) =>
        serving.Stores.RunOperationAsync(StoreName.TlsSrpAccounts, operation, arguments, writer, TestContext.CancellationToken);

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
        public List<string> Members { get; } = [];

        public void Text(string name, string? value) => Members.Add($"{name}={value}");

        public void Number(string name, long value) => Members.Add($"{name}={value}");

        public void Flag(string name, bool value) => Members.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Members.Add($"{name}={Encoding.UTF8.GetString(value.Span)}");

        public void BeginList(string name) => Members.Add($"list {name}");

        public void BeginItem() => Members.Add("item");

        public void EndItem() => Members.Add("end item");

        public void EndList() => Members.Add("end list");
    }
}
