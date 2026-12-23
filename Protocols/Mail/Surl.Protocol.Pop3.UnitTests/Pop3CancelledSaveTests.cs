using Surl.Content;
using Surl.MailStore;
using static Surl.Protocol.Pop3.Pop3TestExchange;

namespace Surl.Protocol.Pop3;

/// <summary>
/// The messages <c>QUIT</c> removed are gone from the data directory even when the exchange is cancelled, as
/// shutdown cancels it, straight after the removal (BL-2969). No network.
/// </summary>
[TestClass]
public sealed class Pop3CancelledSaveTests
{
    [TestMethod]
    public async Task ServeAsync_CancelledOnceQuitRemovedAMessage_ARestartOverTheFilesNoLongerHoldsIt()
    {
        var clock = new ManualTimeProvider();
        var files = new MailStoreFiles(new InMemoryContentFileSystem(clock), Path.Join(InMemoryContentFileSystem.RootPath, "state"));
        using var events = new CancellingEventPublisher();
        var store = await MailboxStore.LoadAsync(files, ["u"], allowAnonymous: false, clock, events: events);
        Seed(store, "u@x", [Message]);
        await store.SaveChangesAsync(CancellationToken.None);
        events.IsArmed = true;

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => ServeAsync(store, Login + "DELE 1\r\nQUIT\r\n", clock, events.Exchange.Token));

        var reloaded = await MailboxStore.LoadAsync(files, ["u"], allowAnonymous: false, clock);
        Assert.IsEmpty(Inbox(reloaded, "u"));
    }
}
