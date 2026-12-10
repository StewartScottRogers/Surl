using System.Text;

namespace Surl.Protocol.Abstractions;

/// <summary>The <see cref="ISurlStore"/> contract, shown with a small test-only store (ADR-0200, decision 2).</summary>
[TestClass]
public sealed class SurlStoreContractTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private sealed class NotesStore : ISurlStore
    {
        public List<string> Notes { get; } = ["first"];

        public StoreName Name { get; } = new("notes");

        public IReadOnlyList<StoreName> Dependencies { get; } = [];

        public IReadOnlyList<StoreName> LoadsAfter { get; } = [];

        public IReadOnlyList<StoreAgreement> Agreements { get; } = [];

        public string? FolderName => "notes";

        public Task ResetAsync(CancellationToken cancellationToken)
        {
            Notes.Clear();
            Notes.Add("first");
            return Task.CompletedTask;
        }

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
        {
            var taken = Notes.ToArray();
            return Task.FromResult(new StoreSnapshot(taken.Sum(note => (long)note.Length), _ =>
            {
                Notes.Clear();
                Notes.AddRange(taken);
                return Task.CompletedTask;
            }));
        }

        public async Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken)
        {
            await using var stream = await context.Folder.OpenReadAsync("notes.txt", cancellationToken);
            if (stream is null)
            {
                return;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            Notes.Clear();
            Notes.AddRange((await reader.ReadToEndAsync(cancellationToken)).Split('\n'));
        }

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) =>
            folder.WriteReplacingAsync("notes.txt", Encoding.UTF8.GetBytes(string.Join('\n', Notes)), cancellationToken);
    }

    [TestMethod]
    public async Task Restore_AfterTheStoreChanged_ReturnsTheStoreToTheSnapshot()
    {
        var store = new NotesStore();
        var snapshot = await ((ISurlStore)store).TakeSnapshotAsync(100, Token);
        store.Notes.Add("second");
        Assert.AreEqual(5, snapshot.ByteCount);

        await snapshot.RestoreAsync(Token);

        CollectionAssert.AreEqual(new[] { "first" }, store.Notes);
    }

    [TestMethod]
    public async Task Reset_AfterTheStoreChanged_ReturnsTheStoreToItsStart()
    {
        var store = new NotesStore();
        store.Notes.Add("second");
        await store.ResetAsync(Token);
        CollectionAssert.AreEqual(new[] { "first" }, store.Notes);
    }

    [TestMethod]
    public async Task SaveThenLoad_ThroughAFolder_ReproducesTheStore()
    {
        var folder = new InMemoryStoreFolder();
        var saved = new NotesStore();
        saved.Notes.Add("second");
        await saved.SaveAsync(folder, Token);

        var loaded = new NotesStore();
        await loaded.LoadAsync(new StoreLoadContext(folder, new InMemoryStoreFolder()), Token);
        CollectionAssert.AreEqual(new[] { "first", "second" }, loaded.Notes);

        var empty = new NotesStore();
        await empty.LoadAsync(new StoreLoadContext(new InMemoryStoreFolder(), folder), Token);
        CollectionAssert.AreEqual(new[] { "first" }, empty.Notes);
    }

    [TestMethod]
    public void Instance_ByDefault_IsTheStoreItself()
    {
        ISurlStore store = new NotesStore();
        Assert.AreSame(store, store.Instance);
    }

    [TestMethod]
    public async Task StoreAgreement_CarriesItsPartnerAndRunsItsAgreement()
    {
        var ran = false;
        var agreement = new StoreAgreement(new StoreName("accounts"), _ =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        await agreement.AgreeAsync(Token);
        Assert.IsTrue(ran);
        Assert.AreEqual("accounts", agreement.Partner.Text);
    }

    [TestMethod]
    public void StoreLoadException_CarriesTheFileAndTheReason()
    {
        var exception = new StoreLoadException("bus/x.json", "bad token");
        Assert.AreEqual("bus/x.json", exception.FilePath);
        Assert.AreEqual("bad token", exception.Reason);
        Assert.AreEqual("Could not read bus/x.json: bad token", exception.Message);
    }
}
