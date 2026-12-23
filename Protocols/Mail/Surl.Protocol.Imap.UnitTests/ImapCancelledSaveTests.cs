using System.Text;
using Surl.Content;
using Surl.MailStore;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Imap.ImapTestExchange;

namespace Surl.Protocol.Imap;

/// <summary>
/// A change IMAP made to the mail store is in the data directory even when the exchange is cancelled, as shutdown
/// cancels it, straight after the change (BL-2969). No network.
/// </summary>
[TestClass]
public sealed class ImapCancelledSaveTests
{
    [TestMethod]
    [DataRow("a APPEND INBOX {5}\r\nhello\r\n", DisplayName = "APPEND")]
    [DataRow("a CREATE Sent\r\n", DisplayName = "CREATE")]
    [DataRow("a SELECT INBOX\r\nb STORE 1 +FLAGS (\\Seen)\r\n", DisplayName = "STORE")]
    [DataRow("a SELECT INBOX\r\nb FETCH 1:2 BODY[]\r\n", DisplayName = "FETCH setting Seen, cut off between two messages")]
    [DataRow("a SELECT INBOX\r\nb COPY 1 Other\r\n", DisplayName = "COPY")]
    [DataRow("a SELECT INBOX\r\nb MOVE 1 Other\r\n", DisplayName = "MOVE")]
    [DataRow("a SELECT INBOX\r\nb EXPUNGE\r\n", DisplayName = "EXPUNGE")]
    [DataRow("a SELECT INBOX\r\nb CLOSE\r\n", DisplayName = "CLOSE")]
    public async Task ServeAsync_CancelledOnceTheStoreChanged_ARestartOverTheFilesHoldsTheChange(string commands)
    {
        var clock = new ManualTimeProvider();
        var files = new MailStoreFiles(new InMemoryContentFileSystem(clock), Path.Join(InMemoryContentFileSystem.RootPath, "state"));
        using var events = new CancellingEventPublisher();
        var store = await MailboxStore.LoadAsync(files, [], allowAnonymous: true, clock, events: events);
        Deliver(store, string.Empty, 2);
        Create(store, string.Empty, "Other");
        Assert.AreEqual(MailStoreOutcome.Succeeded, store.ChangeFlags(store.ViewFor(string.Empty), "INBOX", 2, MailFlagChange.Add, MailFlags.Deleted, out _));
        await store.SaveChangesAsync(CancellationToken.None);
        var before = Describe(store);
        events.IsArmed = true;

        // The next write after the change finds the exchange cancelled.
        var connection = new InMemoryConnection(Bytes(commands));
        var shutdown = events.Exchange.Token;
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => Server(store).ServeAsync(connection, Context(clock, shutdown, shutdownToken: shutdown)));

        var reloaded = await MailboxStore.LoadAsync(files, [], allowAnonymous: true, clock);
        Assert.AreNotEqual(before, Describe(store));
        Assert.AreEqual(Describe(store), Describe(reloaded));
    }

    // Every mailbox with its messages' UIDs and flags.
    private static string Describe(MailboxStore store)
    {
        var view = store.ViewFor(string.Empty);
        var text = new StringBuilder();
        foreach (var name in store.ListMailboxes(view))
        {
            Assert.AreEqual(MailStoreOutcome.Succeeded, store.ReadMailbox(view, name, out var snapshot));
            text.Append(name).Append(':').AppendJoin(',', snapshot!.Messages.Select(message => $"{message.Uid}={message.Flags}")).Append(';');
        }

        return text.ToString();
    }
}
