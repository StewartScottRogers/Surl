using System.Security.Cryptography;
using System.Text;
using Surl.Content;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>compression_dictionaries</c> store (ADR-0214 decision 8) over rules made directly, with no server started: a test adds,
/// removes and lists dictionary rules and reads the answers recorded, through the generic operations, and resets, snapshots and
/// restores them with the instance.
/// </summary>
[TestClass]
public sealed class CompressionDictionaryStoreOperationsTests
{
    private static readonly StoreName Dictionaries = new("compression_dictionaries");

    public TestContext TestContext { get; set; } = null!;

    private static (TestStoreInstance Instance, CompressionDictionaryRules Rules) Create(IReadOnlyList<CompressionDictionaryRule>? configured = null)
    {
        var files = new InMemoryContentFileSystem(TimeProvider.System);
        var content = new ContentStore(InMemoryContentFileSystem.RootPath, files, ContentExposureOptions.ServeEverythingInsideTheRoot);
        var rules = new CompressionDictionaryRules(content, configured ?? []);
        var instance = TestStoreInstance.Create(files: files, additionalStoresOverEvents: [events => CompressionDictionaryStoreRegistration.For(rules, events)]);

        return (instance, rules);
    }

    private static CompressionDictionaryRule Configured(string path)
    {
        Assert.IsTrue(CompressionDictionaryRule.TryCreate(path, null, null, "cfg", out var rule, out _));

        return rule!;
    }

    private Task<TestStoreResultWriter> RunAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given) =>
        RunWithWriterAsync(instance, operation, given);

    private async Task<TestStoreResultWriter> RunWithWriterAsync(TestStoreInstance instance, string operation, (string Name, object Value)[] given)
    {
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(
            Dictionaries,
            operation,
            given.ToDictionary(
                pair => pair.Name,
                pair => pair.Value switch
                {
                    string text => StoreArgumentValue.Text(text),
                    _ => StoreArgumentValue.Flag((bool)pair.Value),
                },
                StringComparer.Ordinal),
            writer,
            TestContext.CancellationToken);

        return writer;
    }

    private async Task<string> RefusalOfAsync(TestStoreInstance instance, string operation, params (string Name, object Value)[] given) =>
        (await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(instance, operation, given))).Message;

    private Task PutFileAsync(TestStoreInstance instance, string path, string text) =>
        instance.Stores.SeedFileAsync(path, new MemoryStream(Encoding.UTF8.GetBytes(text)), TestContext.CancellationToken);

    private static string HexHash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [TestMethod]
    public async Task DescribeStores_TheStore_ListsTheFourOperationsWithTheirKinds()
    {
        var (instance, _) = Create();
        await using var _1 = instance;

        var store = instance.Stores.DescribeStores().Single(description => description.Store == Dictionaries);

        CollectionAssert.AreEqual(new[] { "add_dictionary", "remove_dictionary", "list_dictionaries", "read_uses" }, store.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Read },
            store.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "path", "match", "match_dest", "id", "keep_on_reset" },
            store.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task AddDictionary_WithEveryArgument_HoldsTheRuleAndPublishesSeeded()
    {
        var (instance, rules) = Create();
        await using var _1 = instance;
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "add_dictionary", ("path", "/d.bin"), ("match", "/pages/*"), ("match_dest", "document, script"), ("id", "v1"), ("keep_on_reset", true));

        var rule = rules.RuleForDictionaryAt("/d.bin")!;
        Assert.AreEqual(("/pages/*", "v1"), (rule.Pattern.Text, rule.Id));
        CollectionAssert.AreEqual(new[] { "document", "script" }, rule.MatchDestinations.ToArray());
        var changed = TestStoreChanges.Drain(subscription).Single();
        Assert.AreEqual((Dictionaries, "/d.bin", null), (changed.Store, changed.Name, changed.ByteCount));
        Assert.AreEqual(StoreChange.Seeded, changed.Change);
    }

    [TestMethod]
    public async Task AddDictionary_OnlyThePath_MatchesTheWholeSite()
    {
        var (instance, rules) = Create();
        await using var _1 = instance;

        await RunAsync(instance, "add_dictionary", ("path", "/d.bin"));

        Assert.AreEqual("/*", rules.RuleForDictionaryAt("/d.bin")!.Pattern.Text);
    }

    [TestMethod]
    public async Task AddDictionary_Refusals_NameTheArgument()
    {
        var (instance, rules) = Create([Configured("/taken.bin")]);
        await using var _1 = instance;

        Assert.StartsWith("path:", await RefusalOfAsync(instance, "add_dictionary", ("path", "no-slash")));
        Assert.StartsWith("match", await RefusalOfAsync(instance, "add_dictionary", ("path", "/d.bin"), ("match", "/(a|b)")));
        Assert.StartsWith("match_dest:", await RefusalOfAsync(instance, "add_dictionary", ("path", "/d.bin"), ("match_dest", "bad dest")));
        Assert.StartsWith("id:", await RefusalOfAsync(instance, "add_dictionary", ("path", "/d.bin"), ("id", "tab\there")));
        Assert.StartsWith("path:", await RefusalOfAsync(instance, "add_dictionary", ("path", "/taken.bin")));
        Assert.AreEqual(1, rules.Rules.Count);
    }

    [TestMethod]
    public async Task AddDictionary_TheSeventeenthRule_IsRefused()
    {
        var (instance, rules) = Create();
        await using var _1 = instance;
        for (var index = 0; index < CompressionDictionaryRules.MaxRules; index++)
        {
            await RunAsync(instance, "add_dictionary", ("path", $"/d{index}.bin"));
        }

        var refusal = await RefusalOfAsync(instance, "add_dictionary", ("path", "/one-more.bin"));

        Assert.Contains("16", refusal);
        Assert.AreEqual(CompressionDictionaryRules.MaxRules, rules.Rules.Count);
    }

    [TestMethod]
    public async Task RemoveDictionary_AHeldRule_RemovesItAndPublishesRemoved()
    {
        var (instance, rules) = Create();
        await using var _1 = instance;
        await RunAsync(instance, "add_dictionary", ("path", "/d.bin"));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(instance, "remove_dictionary", ("path", "/d.bin"));

        Assert.IsNull(rules.RuleForDictionaryAt("/d.bin"));
        var changed = TestStoreChanges.Drain(subscription).Single();
        Assert.AreEqual(("removed", "/d.bin"), (changed.Change.Text, changed.Name));
    }

    [TestMethod]
    public async Task RemoveDictionary_NoSuchRule_IsRefusedNamingPath()
    {
        var (instance, _) = Create();
        await using var _1 = instance;

        var refusal = await RefusalOfAsync(instance, "remove_dictionary", ("path", "/none.bin"));

        Assert.StartsWith("path:", refusal);
    }

    [TestMethod]
    public async Task ListDictionaries_ShowsTheHashOfTheFileNowAndAPutFileChangesIt()
    {
        var (instance, _) = Create();
        await using var _1 = instance;
        await RunAsync(instance, "add_dictionary", ("path", "/d.bin"), ("match", "/pages/*"), ("match_dest", "document"), ("id", "v1"));
        await PutFileAsync(instance, "/d.bin", "first");

        var before = await RunAsync(instance, "list_dictionaries");
        await PutFileAsync(instance, "/d.bin", "second version");
        var after = await RunAsync(instance, "list_dictionaries");

        CollectionAssert.AreEqual(
            new[] { "dictionaries[", "path=/d.bin", "match=/pages/*", "match_dest=document", "id=v1", $"sha256_hex={HexHash("first")}", "size=5", "keep_on_reset=False", "]" },
            before.Written.Where(line => line is not ("[" or "{" or "}")).ToArray());
        Assert.Contains($"sha256_hex={HexHash("second version")}", after.Written);
        Assert.Contains("size=14", after.Written);
    }

    [TestMethod]
    public async Task ListDictionaries_AFileThatIsMissing_HasNoHashAndNoSize()
    {
        var (instance, _) = Create([Configured("/gone.bin")]);
        await using var _1 = instance;

        var listed = await RunAsync(instance, "list_dictionaries");

        Assert.Contains("sha256_hex=", listed.Written);
        Assert.IsFalse(listed.Written.Any(line => line.StartsWith("size=", StringComparison.Ordinal)));
        Assert.Contains("keep_on_reset=True", listed.Written);
    }

    [TestMethod]
    public async Task ListDictionaries_AFilePastTheLimit_HasASizeAndNoHash()
    {
        var (instance, _) = Create();
        await using var _1 = instance;
        await RunAsync(instance, "add_dictionary", ("path", "/big.bin"));
        await instance.Stores.SeedFileAsync("/big.bin", new MemoryStream(new byte[(int)CompressionDictionaryRules.MaxDictionaryBytes + 1]), TestContext.CancellationToken);

        var listed = await RunAsync(instance, "list_dictionaries");

        Assert.Contains("sha256_hex=", listed.Written);
        Assert.Contains($"size={CompressionDictionaryRules.MaxDictionaryBytes + 1}", listed.Written);
    }

    [TestMethod]
    public async Task UsesAndMisses_ArePublishedWithTheirReasonsAndReadBackWithNoPublishing()
    {
        var (instance, rules) = Create();
        await using var _1 = instance;
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        rules.RecordUse(new CompressionDictionaryUse("/pages/a.html", "/d.bin", "dcz", null, "v1", 100, 40));
        rules.RecordUse(new CompressionDictionaryUse("/pages/b.html", null, "dcb", "hash-mismatch", null, 0, 0));
        var published = TestStoreChanges.Drain(subscription);
        var read = await RunAsync(instance, "read_uses");
        var publishedByTheRead = TestStoreChanges.Drain(subscription);

        Assert.AreEqual(2, published.Count);
        Assert.AreEqual(("used", "/pages/a.html", 40L), (published[0].Change.Text, published[0].Name, published[0].ByteCount));
        Assert.AreEqual(("missed", "/pages/b.html hash-mismatch", null), (published[1].Change.Text, published[1].Name, published[1].ByteCount));
        Assert.AreEqual(0, publishedByTheRead.Count);
        CollectionAssert.AreEqual(
            new[]
            {
                "uses[", "path=/pages/a.html", "dictionary_path=/d.bin", "coding=dcz", "reason=", "dictionary_id=v1", "original_bytes=100", "encoded_bytes=40",
                "path=/pages/b.html", "dictionary_path=", "coding=dcb", "reason=hash-mismatch", "dictionary_id=", "original_bytes=0", "encoded_bytes=0", "]",
            },
            read.Written.Where(line => line is not ("[" or "{" or "}")).ToArray());
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_KeepConfiguredAndKeptRulesDropTheOthersAndPutBackEveryRule()
    {
        var (instance, rules) = Create([Configured("/cfg.bin")]);
        await using var _1 = instance;
        await RunAsync(instance, "add_dictionary", ("path", "/kept.bin"), ("keep_on_reset", true));
        await RunAsync(instance, "add_dictionary", ("path", "/dropped.bin"));
        rules.RecordUse(new CompressionDictionaryUse("/a", null, "dcz", "cors", null, 0, 0));
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());
        var snapshot = await instance.Stores.TakeSnapshotAsync(Dictionaries, TestContext.CancellationToken);

        await instance.Stores.ResetAsync(Dictionaries, TestContext.CancellationToken);
        var afterReset = rules.Rules.Select(rule => rule.Path).ToArray();
        var usesAfterReset = rules.Uses.Count;
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "/cfg.bin", "/kept.bin" }, afterReset);
        Assert.AreEqual(0, usesAfterReset);
        CollectionAssert.AreEqual(new[] { "/cfg.bin", "/kept.bin", "/dropped.bin" }, rules.Rules.Select(rule => rule.Path).ToArray());
        CollectionAssert.AreEqual(new[] { "reset", "restored" }, TestStoreChanges.Drain(subscription).Select(change => change.Change.Text).ToArray());
    }

    [TestMethod]
    public async Task RunOperation_AlreadyCancelled_ThrowsCancelledAndAddsNothing()
    {
        var (instance, rules) = Create();
        await using var _1 = instance;
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => instance.Stores.RunOperationAsync(
                Dictionaries, "add_dictionary", new Dictionary<string, StoreArgumentValue> { ["path"] = StoreArgumentValue.Text("/d.bin") }, new TestStoreResultWriter(), cancelled.Token));

        Assert.AreEqual(0, rules.Rules.Count);
    }

    [TestMethod]
    public void For_NullArguments_AreRefused()
    {
        var content = new ContentStore(InMemoryContentFileSystem.RootPath, new InMemoryContentFileSystem(TimeProvider.System), ContentExposureOptions.ServeEverythingInsideTheRoot);

        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryStoreRegistration.For(null!, new SurlEventStream(TimeProvider.System)));
        Assert.ThrowsExactly<ArgumentNullException>(() => CompressionDictionaryStoreRegistration.For(new CompressionDictionaryRules(content, []), null!));
    }
}
