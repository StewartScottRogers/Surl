using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Content;

/// <summary>A change to the object metadata index names the exchange that made it, and none when the test made it (BL-3001).</summary>
[TestClass]
public sealed class ObjectMetadataIndexExchangeIdTests
{
    private const long ExchangeId = 7;

    public TestContext TestContext { get; set; } = null!;

    private static (ObjectMetadataIndex Index, RecordingSurlEventPublisher Events) Index()
    {
        var fileSystem = new InMemoryContentFileSystem(TimeProvider.System);
        var root = InMemoryContentFileSystem.RootPath;
        fileSystem.CreateDirectory(Path.Join(root, "dir"));
        fileSystem.CreateFileForAsyncWrite(Path.Join(root, "a.txt")).Dispose();
        var events = new RecordingSurlEventPublisher();

        return (new ObjectMetadataIndex(fileSystem, root, persists: false, events: events), events);
    }

    private static ContentCaller Caller() => ContentCaller.ForExchange(
        new ExchangeContext(ExchangeId, new ListenUrl("s3", "127.0.0.1", 9000).WithBoundPort(9000), new IPEndPoint(IPAddress.Loopback, 9000), new IPEndPoint(IPAddress.Loopback, 50000), new RecordingExchangeLog(), TimeProvider.System, CancellationToken.None),
        null);

    [TestMethod]
    public async Task Changes_MadeByAnExchange_NameIt()
    {
        var (index, events) = Index();
        var caller = Caller();

        await index.StoreAsync("a.txt", new ObjectMetadata(), caller, TestContext.CancellationToken);
        await index.StoreFolderObjectAsync("dir/", new ObjectMetadata(), caller, TestContext.CancellationToken);
        await index.ForgetFolderObjectAsync("dir/", caller, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new long?[] { ExchangeId, ExchangeId, ExchangeId }, events.Events.OfType<StoreChangedEvent>().Select(change => change.ExchangeId).ToArray());
    }

    [TestMethod]
    public async Task Changes_MadeByTheTest_NameNoExchange()
    {
        var (index, events) = Index();

        await index.StoreAsync("a.txt", new ObjectMetadata(), TestContext.CancellationToken);
        await index.StoreFolderObjectAsync("dir/", new ObjectMetadata(), TestContext.CancellationToken);
        await index.ForgetFolderObjectAsync("dir/", TestContext.CancellationToken);

        CollectionAssert.AreEqual(new long?[] { null, null, null }, events.Events.OfType<StoreChangedEvent>().Select(change => change.ExchangeId).ToArray());
    }

    [TestMethod]
    public async Task Changes_WithANullCaller_Throw()
    {
        var (index, _) = Index();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => index.StoreAsync("a.txt", new ObjectMetadata(), null!, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => index.StoreFolderObjectAsync("dir/", new ObjectMetadata(), null!, TestContext.CancellationToken));
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => index.ForgetFolderObjectAsync("dir/", null!, TestContext.CancellationToken));
    }
}
