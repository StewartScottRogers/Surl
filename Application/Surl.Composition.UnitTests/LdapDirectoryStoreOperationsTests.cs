using System.Text.Json;
using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The LDAP directory's <c>add_entries</c> and <c>read_ldif</c> operations, run by name through
/// <see cref="ComposedStores.RunOperationAsync"/> (ADR-0200 decision 5, BL-2502), show what the typed members show.
/// No network.
/// </summary>
[TestClass]
public sealed class LdapDirectoryStoreOperationsTests
{
    private const string EntryLdif = "dn: dc=example,dc=com\nobjectClass: domain\ndc: example\nuserPassword: secret\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_TheDirectory_DescribesAddEntriesAndReadLdif()
    {
        await using var running = await ComposeAsync();

        var directory = running.Stores.DescribeStores().Single(description => description.Store == StoreName.Directory);

        CollectionAssert.AreEqual(new[] { "add_entries", "read_ldif" }, directory.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.Read },
            directory.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(new[] { "ldif", "keep_on_reset" }, directory.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_AddEntries_ReadsBackAsTheTypedSeedDoesAndPublishesSeeded()
    {
        await using var running = await ComposeAsync();
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        await RunAsync(running, "add_entries", ("ldif", StoreArgumentValue.Text(EntryLdif)));

        Assert.IsTrue(subscription.TryRead(out var published));
        Assert.AreEqual(StoreChange.Seeded, ((StoreChangedEvent)published!).Change);
        Assert.AreEqual(StoreKind.Directory, ((StoreChangedEvent)published).Store);
        StringAssert.Contains(running.Stores.ReadDirectoryLdif().Value!, "dn: dc=example,dc=com\n");
    }

    [TestMethod]
    public async Task RunOperationAsync_AddEntriesKeptOnReset_SurvivesAResetAndOneNotKeptDoesNot()
    {
        await using var running = await ComposeAsync();
        await RunAsync(running, "add_entries", ("ldif", StoreArgumentValue.Text(EntryLdif)), ("keep_on_reset", StoreArgumentValue.Flag(true)));
        await RunAsync(
            running,
            "add_entries",
            ("ldif", StoreArgumentValue.Text("dn: ou=dropped,dc=example,dc=com\nobjectClass: organizationalUnit\nou: dropped\n")));

        await running.Stores.ResetAsync(StoreKind.Directory, TestContext.CancellationToken);

        var ldif = running.Stores.ReadDirectoryLdif().Value!;
        StringAssert.Contains(ldif, "dn: dc=example,dc=com\n");
        Assert.IsFalse(ldif.Contains("ou=dropped", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task RunOperationAsync_ReadLdif_WritesTheTypedReadsLdifWithoutAUserPassword()
    {
        await using var running = await ComposeAsync();
        await running.Stores.SeedEntriesAsync(EntryLdif, TestContext.CancellationToken);
        await using var subscription = running.Events.Subscribe(new SurlEventSubscriptionOptions());

        var result = await RunAsync(running, "read_ldif");

        var ldif = result.GetProperty("ldif").GetString();
        Assert.AreEqual(running.Stores.ReadDirectoryLdif().Value, ldif);
        Assert.IsFalse(ldif!.Contains("userPassword", StringComparison.Ordinal));
        Assert.IsFalse(subscription.TryRead(out _));
    }

    [TestMethod]
    public async Task RunOperationAsync_AddEntriesOfBadLdif_RefusesWithTheTypedMembersText()
    {
        await using var running = await ComposeAsync();
        var typed = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => running.Stores.SeedEntriesAsync("not ldif", TestContext.CancellationToken));

        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(running, "add_entries", ("ldif", StoreArgumentValue.Text("not ldif"))));

        Assert.AreEqual(typed.Message, refused.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_AddEntriesWithACancelledToken_IsCancelled()
    {
        await using var running = await ComposeAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => running.Stores.RunOperationAsync(
            StoreName.Directory,
            "add_entries",
            new Dictionary<string, StoreArgumentValue> { ["ldif"] = StoreArgumentValue.Text(EntryLdif) },
            new JsonStoreResultWriter(new Utf8JsonWriter(new MemoryStream())),
            cancelled.Token));
    }

    [TestMethod]
    public async Task RunOperationAsync_ReadLdifOverTheReadBound_IsRefused()
    {
        await using var running = await ComposeAsync();
        var value = new string('a', 1_000_000);
        for (var batch = 0; batch < 2; batch++)
        {
            var ldif = string.Concat(Enumerable.Range(batch * 9, 9).Select(index => $"dn: o=big{index}\ndescription: {value}\n\n"));
            await running.Stores.SeedEntriesAsync(ldif, TestContext.CancellationToken);
        }

        var refused = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(() => RunAsync(running, "read_ldif"));

        Assert.AreEqual(running.Stores.ReadDirectoryLdif().Reason, refused.Message);
    }

    private async Task<JsonElement> RunAsync(ComposedServing running, string operation, params (string Name, StoreArgumentValue Value)[] arguments)
    {
        using var stream = new MemoryStream();
        await using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            await running.Stores.RunOperationAsync(
                StoreName.Directory,
                operation,
                arguments.ToDictionary(argument => argument.Name, argument => argument.Value),
                new JsonStoreResultWriter(json),
                TestContext.CancellationToken);
            json.WriteEndObject();
        }

        return JsonDocument.Parse(stream.ToArray()).RootElement.Clone();
    }

    private async Task<ComposedServing> ComposeAsync()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--allow-anonymous", "ldap://127.0.0.1:0"]).CommandLine!,
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return start.Serving!;
    }
}
