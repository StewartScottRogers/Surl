using System.Text;
using Surl.Content;
using Surl.Core;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Each content operation run by name through <see cref="ComposedStores.RunOperationAsync"/> gives the answer, events
/// and refusals of the typed member it matches (ADR-0200 decision 5, BL-2479). No network.
/// </summary>
[TestClass]
public sealed class ContentStoreOperationsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_TheContentStore_ListsItsSixOperationsWithTheirKinds()
    {
        await using var serving = await ComposeAsync();

        var content = serving.Stores.DescribeStores().Single(store => store.Store == StoreName.Content);

        CollectionAssert.AreEqual(
            new[] { "put_file", "read_file", "list_folder", "delete_file", "set_read_only", "create_folder" },
            content.Operations.Select(operation => operation.Name).ToArray());
        Assert.AreEqual(StoreOperationKind.Read, content.Operations.Single(operation => operation.Name == "read_file").Kind);
        Assert.AreEqual(StoreOperationKind.List, content.Operations.Single(operation => operation.Name == "list_folder").Kind);
        Assert.AreEqual(StoreOperationKind.Seed, content.Operations.Single(operation => operation.Name == "put_file").Kind);
    }

    [TestMethod]
    public async Task PutFile_AWrittenAHiddenAndATooLargeFile_GiveTheTypedMembersAnswersAndEvents()
    {
        await using var serving = await ComposeAsync("--max-filesize", "4");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var written = await RunAsync(serving, "put_file", Args(("request_path", Text("/a.txt")), ("contents", Bytes("abc"))));
        var hidden = await RunAsync(serving, "put_file", Args(("request_path", Text("/.surl/x")), ("contents", Bytes("abc"))));
        var tooLarge = await RunAsync(serving, "put_file", Args(("request_path", Text("/b.txt")), ("contents", Bytes("abcdefgh"))));

        Assert.AreEqual("outcome=written", written);
        Assert.AreEqual("outcome=not_permitted", hidden);
        Assert.AreEqual("outcome=too_large", tooLarge);
        using var typed = new MemoryStream(Encoding.ASCII.GetBytes("abc"));
        Assert.AreEqual(ContentUploadResult.NotPermitted, await serving.Stores.SeedFileAsync("/.surl/x", typed, TestContext.CancellationToken));
        Assert.IsTrue(subscription.TryRead(out var published));
        Assert.AreEqual(StoreChange.Seeded, ((StoreChangedEvent)published!).Change);
    }

    [TestMethod]
    public async Task ReadFile_AFileAMissingOneAHiddenOneAndABadPath_MatchTheTypedMember()
    {
        await using var serving = await ComposeAsync();
        await SeedAsync(serving, "/f.txt", "hello");

        var found = await RunAsync(serving, "read_file", Args(("request_path", Text("/f.txt"))));
        var missing = await RunAsync(serving, "read_file", Args(("request_path", Text("/nope.txt"))));
        var hidden = await RunAsync(serving, "read_file", Args(("request_path", Text("/.surl/x"))));
        var bad = await RunAsync(serving, "read_file", Args(("request_path", Text("/a/../f.txt"))));

        var typed = (await serving.Stores.ReadFileAsync("/f.txt", TestContext.CancellationToken)).Value!;
        Assert.AreEqual(
            $"outcome=found;contents=hello;byte_count={typed.ByteCount};modified_at={typed.ModifiedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture)};content_type={typed.ContentType}",
            found);
        Assert.AreEqual("outcome=not_found;reason=No file at /nope.txt.", missing);
        StringAssert.StartsWith(hidden, "outcome=not_found;reason=");
        StringAssert.StartsWith(bad, "outcome=refused;reason=The path is not one a request may name");
    }

    [TestMethod]
    public async Task ReadFile_AFilePastTheBound_IsTooLargeAndAWriterSeesNoBytes()
    {
        await using var serving = await ComposeAsync("--max-filesize", "20000000");
        await using var big = new MemoryStream(new byte[ComposedStores.MaxReadBytes + 1]);
        Assert.AreEqual(ContentUploadResult.Written, await serving.Stores.SeedFileAsync("/big.bin", big, TestContext.CancellationToken));

        var result = await RunAsync(serving, "read_file", Args(("request_path", Text("/big.bin"))));

        StringAssert.StartsWith(result, "outcome=too_large;reason=");
        Assert.DoesNotContain("contents=", result);
    }

    [TestMethod]
    public async Task ListFolder_FilesFoldersACursorAndABadLimit_MatchTheTypedMember()
    {
        await using var serving = await ComposeAsync();
        await SeedAsync(serving, "/d/a", "12");
        await SeedAsync(serving, "/d/b", "3");
        _ = serving.Stores.SeedFolder("/d/sub");

        var all = await RunAsync(serving, "list_folder", Args(("request_path", Text("/d")), ("limit", StoreArgumentValue.Integer(100))));
        var paged = await RunAsync(serving, "list_folder", Args(("request_path", Text("/d")), ("after_name", Text("a")), ("limit", StoreArgumentValue.Integer(1))));
        var badLimit = await RunAsync(serving, "list_folder", Args(("request_path", Text("/d")), ("limit", StoreArgumentValue.Integer(0))));
        var hugeLimit = await RunAsync(serving, "list_folder", Args(("request_path", Text("/d")), ("limit", StoreArgumentValue.Integer(long.MaxValue))));
        var missing = await RunAsync(serving, "list_folder", Args(("request_path", Text("/nope")), ("limit", StoreArgumentValue.Integer(10))));
        var hidden = await RunAsync(serving, "list_folder", Args(("request_path", Text("/.surl")), ("limit", StoreArgumentValue.Integer(10))));
        var badPath = await RunAsync(serving, "list_folder", Args(("request_path", Text("/a/../b")), ("limit", StoreArgumentValue.Integer(10))));

        StringAssert.StartsWith(all, "outcome=found;entries=[name=a,is_folder=False,is_read_only=False,byte_count=2|name=b,is_folder=False,is_read_only=False,byte_count=1|name=sub,is_folder=True,is_read_only=False");
        StringAssert.EndsWith(all, "];has_more=False");
        Assert.AreEqual("outcome=found;entries=[name=b,is_folder=False,is_read_only=False,byte_count=1];has_more=True", paged);
        StringAssert.StartsWith(badLimit, "outcome=refused;reason=The limit must be 1 to 1000.");
        StringAssert.StartsWith(hugeLimit, "outcome=refused;reason=The limit must be 1 to 1000.");
        Assert.AreEqual("outcome=not_found;reason=No folder at /nope.", missing);
        StringAssert.StartsWith(hidden, "outcome=not_found");
        StringAssert.StartsWith(badPath, "outcome=refused");
        var typed = serving.Stores.ListFolder("/d", null, 100, TestContext.CancellationToken).Value!;
        Assert.HasCount(3, typed.Entries);
    }

    [TestMethod]
    public async Task ListFolder_AnEntryWithNoSize_LeavesByteCountOut()
    {
        await using var serving = await ComposeAsync();
        _ = serving.Stores.SeedFolder("/d/sub");

        var typed = serving.Stores.ListFolder("/d", null, 100, TestContext.CancellationToken).Value!;
        var generic = await RunAsync(serving, "list_folder", Args(("request_path", Text("/d")), ("limit", StoreArgumentValue.Integer(100))));

        Assert.AreEqual(typed.Entries.Single().ByteCount is null, !generic.Contains("byte_count=", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task DeleteFile_AFileAnAbsentOneAndABadPath_MatchTheTypedMemberAndPublishDeleted()
    {
        await using var serving = await ComposeAsync();
        await SeedAsync(serving, "/f.txt", "x");
        await using var subscription = serving.Events.Subscribe(new SurlEventSubscriptionOptions());

        var done = await RunAsync(serving, "delete_file", Args(("request_path", Text("/f.txt"))));
        var absent = await RunAsync(serving, "delete_file", Args(("request_path", Text("/f.txt"))));

        Assert.AreEqual("outcome=done", done);
        Assert.AreEqual("outcome=absent", absent);
        Assert.AreEqual(ContentChangeResult.Absent, await serving.Stores.DeleteFileAsync("/f.txt"));
        Assert.IsTrue(subscription.TryRead(out var published));
        Assert.AreEqual(StoreChange.Deleted, ((StoreChangedEvent)published!).Change);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => serving.Stores.DeleteFileAsync("/a/../f.txt"));
        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => RunAsync(serving, "delete_file", Args(("request_path", Text("/a/../f.txt")))));
        Assert.AreEqual("The path is not one a request may name (DotSegment).", refusal.Message);
    }

    [TestMethod]
    public async Task SetReadOnly_AReadOnlyFile_RefusesAWriteAndAWritableOneAcceptsIt()
    {
        await using var serving = await ComposeAsync();
        await SeedAsync(serving, "/f.txt", "x");

        var locked = await RunAsync(serving, "set_read_only", Args(("request_path", Text("/f.txt")), ("is_read_only", StoreArgumentValue.Flag(true))));
        var listed = await RunAsync(serving, "list_folder", Args(("request_path", Text("/")), ("limit", StoreArgumentValue.Integer(10))));
        var lockedWrite = await RunAsync(serving, "put_file", Args(("request_path", Text("/f.txt")), ("contents", Bytes("y"))));
        var unlocked = await RunAsync(serving, "set_read_only", Args(("request_path", Text("/f.txt")), ("is_read_only", StoreArgumentValue.Flag(false))));
        var absent = await RunAsync(serving, "set_read_only", Args(("request_path", Text("/nope")), ("is_read_only", StoreArgumentValue.Flag(true))));

        Assert.AreEqual("outcome=done", locked);
        Assert.AreEqual("outcome=written", lockedWrite);
        StringAssert.Contains(listed, "name=f.txt,is_folder=False,is_read_only=True");
        Assert.AreEqual("outcome=done", unlocked);
        Assert.AreEqual("outcome=absent", absent);
        Assert.AreEqual(ContentChangeResult.Absent, await serving.Stores.SetFileReadOnlyAsync("/nope", true));
    }

    [TestMethod]
    public async Task CreateFolder_AFolderAndAHiddenOne_MatchTheTypedMember()
    {
        await using var serving = await ComposeAsync();

        var made = await RunAsync(serving, "create_folder", Args(("request_path", Text("/made"))));
        var again = await RunAsync(serving, "create_folder", Args(("request_path", Text("/made"))));
        var hidden = await RunAsync(serving, "create_folder", Args(("request_path", Text("/.surl/x"))));

        Assert.AreEqual("outcome=done", made);
        Assert.AreEqual("outcome=exists", again);
        Assert.AreEqual("outcome=" + (serving.Stores.SeedFolder("/.surl/x") == ContentChangeResult.NotPermitted ? "not_permitted" : "other"), hidden);
    }

    [TestMethod]
    public async Task ContentStore_ResetSnapshotAndRestore_StillGoThroughTheRegistration()
    {
        await using var serving = await ComposeAsync();
        await SeedAsync(serving, "/f.txt", "x");

        var snapshot = await serving.Stores.TakeSnapshotAsync(TestContext.CancellationToken);
        _ = await serving.Stores.DeleteFileAsync("/f.txt");
        await serving.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);

        Assert.AreEqual(ComposedReadOutcome.Found, (await serving.Stores.ReadFileAsync("/f.txt", TestContext.CancellationToken)).Outcome);
        await serving.Stores.ResetAsync(TestContext.CancellationToken);
        Assert.AreEqual(ComposedReadOutcome.NotFound, (await serving.Stores.ReadFileAsync("/f.txt", TestContext.CancellationToken)).Outcome);
    }

    [TestMethod]
    public async Task ContentStore_LoadAndSave_DoNothingYet()
    {
        await using var serving = await ComposeAsync();
        var content = serving.Stores.RegisteredStores.Single(store => store.Name == StoreName.Content);
        var folder = new InMemoryStoreFolder();

        await content.LoadAsync(new StoreLoadContext(folder, folder), TestContext.CancellationToken);
        await content.SaveAsync(folder, TestContext.CancellationToken);

        Assert.IsNull(content.FolderName);
        Assert.IsEmpty(await folder.ListAsync(string.Empty, TestContext.CancellationToken));
        CollectionAssert.AreEqual(new[] { StoreName.Directory }, content.LoadsAfter.ToArray());
        CollectionAssert.AreEqual(BuiltInStoreOrder.Before(content.Name).ToArray(), content.Dependencies.ToArray());
        Assert.IsEmpty(content.Agreements);
    }

    private static StoreArgumentValue Text(string value) => StoreArgumentValue.Text(value);

    private static StoreArgumentValue Bytes(string value) => StoreArgumentValue.Bytes(Encoding.ASCII.GetBytes(value));

    private static Dictionary<string, StoreArgumentValue> Args(params (string Name, StoreArgumentValue Value)[] arguments) =>
        arguments.ToDictionary(argument => argument.Name, argument => argument.Value);

    private async Task<string> RunAsync(ComposedServing serving, string operation, IReadOnlyDictionary<string, StoreArgumentValue> arguments)
    {
        var writer = new TextResultWriter();
        await serving.Stores.RunOperationAsync(StoreName.Content, operation, arguments, writer, TestContext.CancellationToken);
        return writer.ToString();
    }

    private async Task SeedAsync(ComposedServing serving, string path, string text)
    {
        await using var contents = new MemoryStream(Encoding.ASCII.GetBytes(text));
        Assert.AreEqual(ContentUploadResult.Written, await serving.Stores.SeedFileAsync(path, contents, TestContext.CancellationToken));
    }

    private async Task<ComposedServing> ComposeAsync(params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--allow-anonymous", "http://127.0.0.1:0/"]),
            new StartTestSeams().Seams with { ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System) },
            TestContext.CancellationToken);
        return start.Serving!;
    }

    private sealed class TextResultWriter : IStoreResultWriter
    {
        private readonly StringBuilder text = new();
        private bool inItem;
        private bool itemHasMember;
        private int itemCount;

        public override string ToString() => text.ToString();

        public void Text(string name, string? value) => Member(name, value);

        public void Number(string name, long value) => Member(name, value.ToString(System.Globalization.CultureInfo.InvariantCulture));

        public void Flag(string name, bool value) => Member(name, value.ToString());

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Member(name, Encoding.ASCII.GetString(value.Span));

        public void BeginList(string name)
        {
            text.Append(';').Append(name).Append("=[");
            itemCount = 0;
        }

        public void BeginItem()
        {
            text.Append(itemCount++ > 0 ? "|" : string.Empty);
            inItem = true;
            itemHasMember = false;
        }

        public void EndItem() => inItem = false;

        public void EndList() => text.Append(']');

        private void Member(string name, string? value)
        {
            var separator = inItem ? (itemHasMember ? "," : string.Empty) : (text.Length > 0 ? ";" : string.Empty);
            text.Append(separator).Append(name).Append('=').Append(value);
            itemHasMember = true;
        }
    }
}
