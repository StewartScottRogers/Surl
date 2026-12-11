using System.Text;
using Surl.Cli;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>MailStoreRegistration.LoadAsync</c> loads the mail store through the <see cref="IStoreFolder"/> seam from the
/// files the load from disk reads, with the same contents and the same refusals (ADR-0200 decision 2, BL-2507).
/// </summary>
[TestClass]
public sealed class MailStoreLoadTests
{
    private const string Url = "imap://127.0.0.1:0/";

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static string MailFolderPath => Path.Join(InMemoryContentFileSystem.RootPath, ".surl", "mail");

    private static SurlCommandLine CommandLine() => StartTestSeams.Parse(Url);

    private static StoreLoadContext ContextOver(InMemoryContentFileSystem fileSystem, bool isDurable = true) => new(
        ContentFileSystemStoreFolder.ForStore(fileSystem, InMemoryContentFileSystem.RootPath, "mail", isDurable),
        ContentFileSystemStoreFolder.ForStateRoot(fileSystem, InMemoryContentFileSystem.RootPath, isDurable));

    // A folder that is not the content file system's own, which the mail store is copied out of.
    private static StoreLoadContext ForeignContextOver(InMemoryContentFileSystem fileSystem)
    {
        var context = ContextOver(fileSystem);
        return new(new ForwardingStoreFolder(context.Folder), new ForwardingStoreFolder(context.StateRoot));
    }

    private async Task<InMemoryContentFileSystem> FileSystemHoldingTwoMessagesAsync()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var store = await MailboxStore.LoadAsync(
            new MailStoreFiles(fileSystem, MailFolderPath), ["ann"], false, TimeProvider.System, cancellationToken: Token);
        Assert.AreEqual(MailStoreOutcome.Succeeded, store.Seed("<ann@x>", "first message"u8).Delivery);
        Assert.AreEqual(MailStoreOutcome.Succeeded, store.Seed("<ann@x>", "second message"u8).Delivery);
        await store.SaveChangesAsync(Token);
        return fileSystem;
    }

    private Task<MailboxStore> LoadAsync(StoreLoadContext context, SurlCommandLine commandLine, MailDomainConfiguration? mailDomains = null) =>
        MailStoreRegistration.LoadAsync(
            context, new MailStoreSettings(commandLine.AllowAnonymous, commandLine.Limits.MaxUploadBytes, commandLine.DeliveredTo), ["ann"], TimeProvider.System, DiscardingSurlEventPublisher.Instance, EmptyFaultPlan.Instance, Token, mailDomains);

    private static List<(uint Uid, byte[] Bytes)> MessagesOf(MailboxStore store)
    {
        var view = store.ViewFor("ann");
        _ = store.ReadMailbox(view, "INBOX", out var snapshot);
        return [.. snapshot!.Messages.Select(message =>
        {
            _ = store.FetchMessage(view, "INBOX", message.Uid, out var bytes);
            return (message.Uid, bytes.ToArray());
        })];
    }

    [TestMethod]
    public async Task LoadAsync_TheFiles_YieldsTheirMailboxesAndMessages()
    {
        var fileSystem = await FileSystemHoldingTwoMessagesAsync();

        var store = await LoadAsync(ForeignContextOver(fileSystem), CommandLine());

        var messages = MessagesOf(store);
        Assert.HasCount(2, messages);
        Assert.AreEqual("second message", Encoding.UTF8.GetString(messages[1].Bytes));
    }

    [TestMethod]
    public async Task LoadAsync_AFolderOnTheContentFileSystem_SavesLaterDeliveriesToItsFiles()
    {
        var fileSystem = await FileSystemHoldingTwoMessagesAsync();
        var store = await LoadAsync(ContextOver(fileSystem), CommandLine());

        Assert.AreEqual(MailStoreOutcome.Succeeded, store.Seed("<ann@x>", "third message"u8).Delivery);
        await store.SaveChangesAsync(Token);
        var reloaded = await LoadAsync(ContextOver(fileSystem), CommandLine());

        Assert.HasCount(3, MessagesOf(reloaded));
    }

    [TestMethod]
    public async Task LoadAsync_NoFiles_IsAnEmptyStoreWithTheCommandLinesSettings()
    {
        var store = await LoadAsync(ContextOver(new InMemoryContentFileSystem(TimeProvider.System), isDurable: false), CommandLine() with { DeliveredTo = true });

        Assert.IsEmpty(MessagesOf(store));
        Assert.IsTrue(store.DeliveredToEnabled);
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedIndex_ThrowsStoreLoadExceptionNamingTheFileAndReason()
    {
        var fileSystem = await FileSystemHoldingTwoMessagesAsync();
        await using (var index = fileSystem.CreateFileForAsyncWrite(Path.Join(MailFolderPath, MailStoreFiles.IndexFileName)))
        {
            await index.WriteAsync("garbage"u8.ToArray(), Token);
        }


        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(() => LoadAsync(ForeignContextOver(fileSystem), CommandLine()));

        Assert.AreEqual(Path.Join(MailFolderPath, MailStoreFiles.IndexFileName), exception.FilePath);
        Assert.AreEqual(MailStoreFiles.MalformedIndexReason, exception.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_AMalformedIndexInAFolderOnTheContentFileSystem_ThrowsStoreLoadExceptionNamingTheRealFile()
    {
        var fileSystem = await FileSystemHoldingTwoMessagesAsync();
        await using (var index = fileSystem.CreateFileForAsyncWrite(Path.Join(MailFolderPath, MailStoreFiles.IndexFileName)))
        {
            await index.WriteAsync("garbage"u8.ToArray(), Token);
        }

        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(() => LoadAsync(ContextOver(fileSystem), CommandLine()));

        Assert.AreEqual(Path.Join(MailFolderPath, MailStoreFiles.IndexFileName), exception.FilePath);
        Assert.AreEqual(MailStoreFiles.MalformedIndexReason, exception.Reason);
    }

    [TestMethod]
    public async Task LoadAsync_ARouteTheStoreRefuses_ThrowsMailRouteException()
    {
        var commandLine = MailboxCompositionTests.WithMail(
            CommandLine(), ["example.com"], [new ConfiguredMailbox("ann@example.com", "a", null)]) with
        {
            MailCatchAlls = [new ConfiguredMailCatchAll("example.com", "x@elsewhere.example")],
        };
        var domains = MailboxComposition.Compose(commandLine, _ => throw new FileNotFoundException(), [], ["gopher"]).Composition!.MailDomains;

        var exception = await Assert.ThrowsExactlyAsync<MailRouteException>(
            () => LoadAsync(ForeignContextOver(new InMemoryContentFileSystem(TimeProvider.System)), commandLine, domains));

        StringAssert.StartsWith(MailboxComposition.DescribeRouteFailure(exception), "(2) ");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LoadAsync_AFileThatCannotBeRead_ThrowsStoreLoadExceptionWithTheFailure(bool isAccessDenied)
    {
        Exception failure = isAccessDenied ? new UnauthorizedAccessException("Access is denied.") : new IOException("The disk failed.");

        var exception = await Assert.ThrowsExactlyAsync<StoreLoadException>(
            () => LoadAsync(new StoreLoadContext(new UnreadableFolder(failure), new UnreadableFolder(failure)), CommandLine()));

        Assert.AreEqual(failure.Message, exception.Reason);
        Assert.AreEqual(Path.Join("somewhere", "index"), exception.FilePath);
    }

    [TestMethod]
    public async Task LoadAsync_NullArguments_Throw()
    {
        var context = ContextOver(new InMemoryContentFileSystem(TimeProvider.System));

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => LoadAsync(null!, CommandLine()));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => MailStoreRegistration.LoadAsync(
            context, null!, ["ann"], TimeProvider.System, DiscardingSurlEventPublisher.Instance, EmptyFaultPlan.Instance, Token));
    }

    private sealed class UnreadableFolder(Exception failure) : IStoreFolder
    {
        public bool IsDurable => false;

        public string Description => "somewhere";

        public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken) => throw failure;

        public Task WriteReplacingAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string path, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListAsync(string folder, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>(["index"]);
    }
}
