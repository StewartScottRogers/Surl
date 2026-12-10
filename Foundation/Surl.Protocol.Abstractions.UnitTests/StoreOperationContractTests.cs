namespace Surl.Protocol.Abstractions.UnitTests;

/// <summary>A store describes its operations as data, shown with a test-only store (ADR-0200, decision 5).</summary>
[TestClass]
public sealed class StoreOperationContractTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private sealed class ShelfStore : ISurlStore
    {
        private readonly List<string> books = ["dune", "emma", "ulysses"];

        public StoreName Name { get; } = new("shelf");

        public IReadOnlyList<StoreName> Dependencies { get; } = [];

        public IReadOnlyList<StoreName> LoadsAfter { get; } = [];

        public IReadOnlyList<StoreAgreement> Agreements { get; } = [];

        public string? FolderName => null;

        public IReadOnlyList<StoreOperation> Operations => [
            new StoreOperation(
                "list_books",
                StoreOperationKind.List,
                "Lists the books.",
                [new StoreArgument("limit", StoreArgumentType.Integer, false, "Most books to list.")],
                ListBooksAsync),
        ];

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreSnapshot(0, _ => Task.CompletedTask));

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;

        private Task ListBooksAsync(StoreArgumentValues arguments, IStoreResultWriter writer, CancellationToken cancellationToken)
        {
            var listed = books.Take((int)(arguments.Integer("limit") ?? books.Count)).ToList();
            writer.Number("count", listed.Count);
            writer.BeginList("books");
            foreach (var book in listed)
            {
                writer.BeginItem();
                writer.Text("title", book);
                writer.EndItem();
            }

            writer.EndList();
            return Task.CompletedTask;
        }
    }

    private sealed class BareStore : ISurlStore
    {
        public StoreName Name { get; } = new("bare");

        public IReadOnlyList<StoreName> Dependencies { get; } = [];

        public IReadOnlyList<StoreName> LoadsAfter { get; } = [];

        public IReadOnlyList<StoreAgreement> Agreements { get; } = [];

        public string? FolderName => null;

        public Task ResetAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreSnapshot(0, _ => Task.CompletedTask));

        public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [TestMethod]
    public void Operations_ByDefault_AreNone()
    {
        ISurlStore store = new BareStore();
        Assert.AreEqual(0, store.Operations.Count);
    }

    [TestMethod]
    public async Task ListOperation_WritesItsResultAsTheExpectedMembers()
    {
        var operation = new ShelfStore().Operations.Single();
        var writer = new RecordingStoreResultWriter();
        var arguments = StoreArgumentValues.Parse(operation, [new("limit", "2")]);

        await operation.RunAsync(arguments, writer, Token);

        Assert.AreEqual(StoreOperationKind.List, operation.Kind);
        CollectionAssert.AreEqual(
            new[]
            {
                "number count=2", "list books", "item", "text title=dune", "end item", "item", "text title=emma",
                "end item", "end list",
            },
            writer.Members);
    }

    [TestMethod]
    public async Task ListOperation_WithoutItsOptionalArgument_ListsEverything()
    {
        var operation = new ShelfStore().Operations.Single();
        var writer = new RecordingStoreResultWriter();

        await operation.RunAsync(StoreArgumentValues.Parse(operation, []), writer, Token);

        Assert.AreEqual("number count=3", writer.Members[0]);
    }

    [TestMethod]
    public void RecordingWriter_RecordsEveryMemberKind()
    {
        var writer = new RecordingStoreResultWriter();
        writer.Text("a", null);
        writer.Flag("b", true);
        writer.Flag("c", false);
        writer.Bytes("d", new byte[3]);

        CollectionAssert.AreEqual(
            new[] { "text a=null", "flag b=true", "flag c=false", "bytes d=3" }, writer.Members);
    }
}
