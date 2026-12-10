using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--seed</c> checks every item before it applies any, treats a store that fails on input or on the disk as a
/// refusal, accepts a folder that already exists, and releases the serving whenever applying seeds throws (BL-2523).
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string BadZone = "dns:add_zone;apex=bad.test;zone_file_text=this is not a zone file";

    private async Task<SurlServerStart> StartAsync(StartTestSeams seams, params string[] arguments) =>
        await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(arguments, ["dns"]).CommandLine!,
            seams.Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System), AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);

    [TestMethod]
    [DataRow("/../x.txt", "DotSegment")]
    [DataRow("/a/../b", "DotSegment")]
    [DataRow("", "NotRooted")]
    [DataRow("/a:b?c", "ColonInSegment")]
    public async Task ComposeAsync_APutFileSeedWhosePathTheStoreRejects_IsRefusedAsExitTwo(string requestPath, string why) =>
        await AssertRefusedAsync(
            $"--seed content:put_file: The path is not one a request may name ({why}).",
            $"content:put_file;request_path={requestPath};contents=a");

    [TestMethod]
    [DataRow("delete_file", "/../x.txt", "DotSegment")]
    [DataRow("create_folder", "/a/../b", "DotSegment")]
    [DataRow("create_folder", "", "NotRooted")]
    public async Task ComposeAsync_AFolderOrDeleteSeedWhosePathTheStoreRejects_IsRefusedAsExitTwo(string operation, string requestPath, string why) =>
        await AssertRefusedAsync(
            $"--seed content:{operation}: The path is not one a request may name ({why}).",
            $"content:{operation};request_path={requestPath}");

    [TestMethod]
    public async Task ComposeAsync_ASetReadOnlySeedWhosePathTheStoreRejects_IsRefusedAsExitTwo() =>
        await AssertRefusedAsync(
            "--seed content:set_read_only: The path is not one a request may name (DotSegment).",
            "content:set_read_only;request_path=/../x;is_read_only=true");

    [TestMethod]
    public async Task ComposeAsync_ABadPathInALaterSeed_IsRefusedBeforeAnyEarlierSeedRuns()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var withDisk = new StartTestSeams().Seams with { DataDirectoryFileSystem = disk };

        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "--seed", "content:put_file;request_path=/first.txt;contents=a", "--seed", "content:put_file;request_path=/../x;contents=b", "http://127.0.0.1:0/"),
            withDisk,
            TestContext.CancellationToken);
        var retry = await SurlServerComposition.ComposeAsync(StartTestSeams.Parse("--directory", "served", "http://127.0.0.1:0/"), withDisk, TestContext.CancellationToken);
        await using var serving = retry.Serving!;

        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        Assert.AreEqual(ComposedReadOutcome.NotFound, (await serving.Stores.ReadFileAsync("/first.txt", TestContext.CancellationToken)).Outcome);
    }

    [TestMethod]
    public async Task ComposeAsync_AKeyspaceSeedWithAnOutOfRangeDatabase_IsRefusedAsExitTwoNotACrash()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["--seed", "keyspace:set_key;database=99;key=a;value=b", "redis://127.0.0.1:0"], ["redis"]).CommandLine!,
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System), AreExtensionsTurnedOn = true },
            TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        StringAssert.StartsWith(Assert.ContainsSingle(start.Failure.Lines), "--seed keyspace:set_key: ");
    }

    [TestMethod]
    public async Task ComposeAsync_AMalformedZoneSeed_IsRefusedAsExitTwoNotACrash()
    {
        var start = await StartAsync(new StartTestSeams(), "--seed", BadZone.Replace("dns:", "zones:", StringComparison.Ordinal), "--allow-anonymous", "dns://127.0.0.1:5300");

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        var line = Assert.ContainsSingle(start.Failure.Lines);
        StringAssert.StartsWith(line, "--seed zones:add_zone: ");
    }

    [TestMethod]
    public async Task ComposeAsync_ADuplicateZoneSeed_IsRefusedAsExitTwo()
    {
        const string Zone = "zones:add_zone;apex=example.com;zone_file_text=$TTL 60\n@ SOA ns hostmaster 1 2 3 4 30\n";
        var start = await StartAsync(new StartTestSeams(), "--seed", Zone, "--seed", Zone, "--allow-anonymous", "dns://127.0.0.1:5300");

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        StringAssert.StartsWith(Assert.ContainsSingle(start.Failure.Lines), "--seed zones:add_zone: ");
    }

    [TestMethod]
    public async Task ComposeAsync_ABadSecondSeed_LeavesTheFirstUnappliedUnderDirectory()
    {
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(Path.GetFullPath("served"));
        var seams = new StartTestSeams();
        var withDisk = seams.Seams with { DataDirectoryFileSystem = disk };

        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "-u", "alice:secret", "--seed", AliceDelivery, "--seed", "content:write_file;pth=/x", "http://127.0.0.1:0/"),
            withDisk,
            TestContext.CancellationToken);
        var retry = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "-u", "alice:secret", "http://127.0.0.1:0/"),
            withDisk,
            TestContext.CancellationToken);
        await using var serving = retry.Serving!;

        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        Assert.IsEmpty(serving.Stores.ListMessages("alice", "inbox").Value!.Messages);
    }

    [TestMethod]
    public async Task ComposeAsync_CreateFolderSeedOfAFolderThatExists_IsAcceptedOnEveryStart()
    {
        var start = await StartWithSeedsAsync("content:create_folder;request_path=/inbox", "content:create_folder;request_path=/inbox");

        Assert.IsNull(start.Failure);
        await start.Serving!.DisposeAsync();
    }

    [TestMethod]
    public async Task ComposeAsync_ADeleteFileSeedOfAFileThatIsAbsent_IsStillRefused() =>
        await AssertRefusedAsync(
            "--seed content:delete_file: the store answered outcome 'absent'",
            "content:delete_file;request_path=/nothing.txt");

    [TestMethod]
    public async Task ComposeAsync_ASeedWhoseStoreFailsOnTheDisk_IsRefusedAsExitTwo()
    {
        var store = new SeedingTestStore("calendar", new IOException("disk full"));

        var start = await StartWithSeedingStoreAsync(store, "calendar:add_event");

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { "--seed calendar:add_event: disk full" }, start.Failure.Lines.ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_ASeedThatCrashes_ReleasesTheServingBeforeItPropagates()
    {
        var store = new SeedingTestStore("calendar", new InvalidCastException("crash"));
        var seams = new StartTestSeams();
        var directory = Path.GetFullPath("served");
        var disk = new InMemoryContentFileSystem(TimeProvider.System);
        disk.CreateDirectory(directory);

        await Assert.ThrowsExactlyAsync<InvalidCastException>(() => SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--directory", "served", "--seed", "calendar:add_event", "http://127.0.0.1:0/"),
            seams.Seams with { DataDirectoryFileSystem = disk, AdditionalStores = [new AdditionalStore(store.Name, _ => store)] },
            TestContext.CancellationToken));

        Assert.IsFalse(seams.IsHeld(directory));
    }

    private async Task<SurlServerStart> StartWithSeedingStoreAsync(SeedingTestStore store, string seed) =>
        await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--seed", seed, "http://127.0.0.1:0"),
            new StartTestSeams().Seams with { AdditionalStores = [new AdditionalStore(store.Name, _ => store)] },
            TestContext.CancellationToken);

    /// <summary>A test-only store whose one seed operation always throws what it is given.</summary>
    private sealed class SeedingTestStore(string name, Exception failure) : ISurlStore
    {
        public StoreName Name { get; } = new(name);

        public IReadOnlyList<StoreName> Dependencies => [];

        public IReadOnlyList<StoreName> LoadsAfter => [];

        public IReadOnlyList<StoreAgreement> Agreements => [];

        public string? FolderName => null;

        public IReadOnlyList<StoreOperation> Operations =>
        [
            new StoreOperation("add_event", StoreOperationKind.Seed, "Always fails.", [], (_, _, _) => throw failure),
        ];

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreSnapshot(0, _ => Task.CompletedTask));

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
