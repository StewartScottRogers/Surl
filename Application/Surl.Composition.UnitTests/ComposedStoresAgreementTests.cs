using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// A store's declared <see cref="StoreAgreement"/> runs after a reset or restore that covers exactly one of the two
/// stores and not after one that covers both (ADR-0200, decision 3; BL-2470), over two test-only stores.
/// </summary>
[TestClass]
public sealed class ComposedStoresAgreementTests
{
    private static readonly StoreName Leader = new("leader");
    private static readonly StoreName Follower = new("follower");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("leader")]
    [DataRow("follower")]
    public async Task Reset_OfExactlyOneOfTheTwo_RunsTheFollowersAgreementOnceAfterThatStore(string covered)
    {
        var (stores, log) = await ComposeWithTwoStoresAsync();

        await stores.ResetAsync([new StoreName(covered)], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { $"reset {covered}", "agreed" }, log);
    }

    [TestMethod]
    public async Task Reset_OfBothOfTheTwo_RunsNoAgreement()
    {
        var (stores, log) = await ComposeWithTwoStoresAsync();

        await stores.ResetAsync([Follower, Leader], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "reset leader", "reset follower" }, log);
    }

    [TestMethod]
    public async Task Reset_OfNeitherOfTheTwo_RunsNoAgreement()
    {
        var (stores, log) = await ComposeWithTwoStoresAsync();

        await stores.ResetAsync([StoreName.Bus], TestContext.CancellationToken);

        Assert.IsEmpty(log);
    }

    [TestMethod]
    public async Task Restore_OfExactlyOneOfTheTwo_RunsTheAgreementAfterIt_AndOfBothRunsNone()
    {
        var (stores, log) = await ComposeWithTwoStoresAsync();
        var snapshot = await stores.TakeSnapshotAsync([Leader, Follower], TestContext.CancellationToken);

        await stores.RestoreAsync(snapshot, [Leader], TestContext.CancellationToken);
        var afterOne = log.ToArray();
        log.Clear();
        await stores.RestoreAsync(snapshot, [Leader, Follower], TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "restore leader", "agreed" }, afterOne);
        CollectionAssert.AreEqual(new[] { "restore leader", "restore follower" }, log);
    }

    [TestMethod]
    public async Task Reset_WhenTheAgreementFails_NamesTheStoreThatDeclaredIt()
    {
        var (stores, log) = await ComposeWithTwoStoresAsync(agreementFails: true);

        var failure = await Assert.ThrowsExactlyAsync<ComposedStoreException>(
            () => stores.ResetAsync([Leader], TestContext.CancellationToken));

        Assert.AreEqual(Follower, failure.Store);
        CollectionAssert.AreEqual(new[] { "reset leader" }, log);
    }

    private async Task<(ComposedStores Stores, List<string> Log)> ComposeWithTwoStoresAsync(bool agreementFails = false)
    {
        var timeProvider = TimeProvider.System;
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse(["http://127.0.0.1:0/"]),
            new StartTestSeams().Seams with
            {
                TimeProvider = timeProvider,
                ContentWithoutDataDirectory = new InMemoryContentFileSystem(timeProvider),
            },
            TestContext.CancellationToken);
        var serving = start.Serving ?? throw new AssertFailedException(string.Join(" ", start.Failure!.Lines));
        List<string> log = [];
        var built = serving.Stores;
        var stores = TestComposedStores.Create(
            built.Content,
            built.MetadataIndex,
            built.Mail,
            built.Bus,
            built.Accounts,
            additionalRegistrations:
            [
                new LoggingStore(Leader, log, []),
                new LoggingStore(Follower, log, [new StoreAgreement(Leader, _ => AgreeAsync(log, agreementFails))]),
            ]);
        log.Clear();
        return (stores, log);
    }

    private static Task AgreeAsync(List<string> log, bool fails)
    {
        if (fails)
        {
            throw new InvalidOperationException("The agreement refused.");
        }

        log.Add("agreed");
        return Task.CompletedTask;
    }

    private sealed class LoggingStore(StoreName name, List<string> log, IReadOnlyList<StoreAgreement> agreements) : ISurlStore
    {
        public StoreName Name => name;

        public IReadOnlyList<StoreName> Dependencies => [];

        public IReadOnlyList<StoreName> LoadsAfter => [];

        public IReadOnlyList<StoreAgreement> Agreements => agreements;

        public string? FolderName => null;

        public Task ResetAsync(CancellationToken cancellationToken)
        {
            log.Add($"reset {name.Text}");
            return Task.CompletedTask;
        }

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreSnapshot(0, _ =>
            {
                log.Add($"restore {name.Text}");
                return Task.CompletedTask;
            }));

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
