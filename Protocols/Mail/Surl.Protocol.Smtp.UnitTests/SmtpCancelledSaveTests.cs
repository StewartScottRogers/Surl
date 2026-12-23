using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Smtp.SmtpTestExchange;

namespace Surl.Protocol.Smtp;

/// <summary>
/// A message SMTP took is in the data directory even when the exchange is cancelled, as shutdown cancels it,
/// straight after the delivery (BL-2969). No network.
/// </summary>
[TestClass]
public sealed class SmtpCancelledSaveTests
{
    [TestMethod]
    public async Task ServeAsync_CancelledOnceDelivered_ARestartOverTheFilesHoldsTheMessage()
    {
        var clock = new ManualTimeProvider();
        var files = new MailStoreFiles(new InMemoryContentFileSystem(clock), Path.Join(InMemoryContentFileSystem.RootPath, "state"));
        using var events = new CancellingEventPublisher();
        var store = await MailboxStore.LoadAsync(files, [], allowAnonymous: true, clock, events: events);
        events.IsArmed = true;

        var connection = new InMemoryConnection(Ascii("EHLO c\r\nMAIL FROM:<a@x>\r\nRCPT TO:<b@y>\r\nDATA\r\nhello\r\n.\r\n"));
        var shutdown = events.Exchange.Token;
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => Server(store).ServeAsync(connection, Context(clock, shutdown, shutdownToken: shutdown)));

        var reloaded = await MailboxStore.LoadAsync(files, [], allowAnonymous: true, clock);
        CollectionAssert.AreEqual(new[] { TraceFields("a@x") + "hello\r\n" }, Inbox(reloaded, string.Empty).ToList());
    }
}
