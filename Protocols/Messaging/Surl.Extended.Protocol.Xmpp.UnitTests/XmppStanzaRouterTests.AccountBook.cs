namespace Surl.Extended.Protocol.Xmpp.UnitTests;

/// <summary>
/// Rosters and offline messages served from the account book (ADR-0204), driven through one server with streams open
/// at once. The expected stanzas are written by hand from RFC 6121 2.1.3 (the roster result), 8.5.2.2.2 and XEP-0160
/// section 2 (held messages, delivered on available presence) and XEP-0203 example 1 (the delay element).
/// </summary>
public sealed partial class XmppStanzaRouterTests
{
    private const string SeedStamp = "2026-12-01T09:30:00Z";

    private static XmppAccountBook NewBook() => new(new ManualTimeProvider());

    private const string DelayedMessage =
        "<message from=\"romeo@im.example.com/orchard\" to=\"juliet@im.example.com\" type=\"chat\" xmlns=\"jabber:client\">" +
        "<body>Wherefore art thou?</body><delay from=\"im.example.com\" stamp=\"" + SeedStamp + "\" xmlns=\"urn:xmpp:delay\" /></message>";

    [TestMethod]
    public async Task AnswerAsync_RosterGetOfOnesOwnWithSeededItems_ListsThemInTheOrderAdded()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", "romeo@im.example.com", "Romeo", "both", ["Friends", "Family"]);
        book.AddRosterItem("juliet@im.example.com", "nurse@im.example.com", null, null, null);
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        var answers = await SendAsync(juliet, "<iq id='r1' type='get'><query xmlns='jabber:iq:roster'/></iq>");

        Assert.AreEqual(
            "<iq type='result' to='juliet@im.example.com/balcony' id='r1'><query xmlns='jabber:iq:roster'>" +
            "<item jid='romeo@im.example.com' name='Romeo' subscription='both'><group>Friends</group><group>Family</group></item>" +
            "<item jid='nurse@im.example.com' subscription='none'/></query></iq>",
            answers);
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterGet_NeverShowsAnotherAccountsItems()
    {
        var book = NewBook();
        book.AddRosterItem("romeo@im.example.com", "juliet@im.example.com", null, "to", null);
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        var answers = await SendAsync(juliet, "<iq id='r1' type='get'><query xmlns='jabber:iq:roster'/></iq>");

        Assert.AreEqual("<iq type='result' to='juliet@im.example.com/balcony' id='r1'><query xmlns='jabber:iq:roster'/></iq>", answers);
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_AvailablePresenceAfterAnOfflineMessageWasSeeded_DeliversItOnceWithItsDelay()
    {
        var book = NewBook();
        book.AddOfflineMessage("juliet@im.example.com", "romeo@im.example.com/orchard", "Wherefore art thou?", null, null, DateTimeOffset.Parse(SeedStamp, System.Globalization.CultureInfo.InvariantCulture));
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        Assert.AreEqual(string.Empty, await SendAsync(juliet, "<message to='im.example.com' type='headline'/>"));
        var delivered = await SendAsync(juliet, "<presence/>");
        var again = await SendAsync(juliet, "<presence/>");

        Assert.AreEqual(DelayedMessage, delivered);
        Assert.AreEqual(string.Empty, again);
        Assert.IsEmpty(book.OfflineMessages());
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_NegativePriorityPresence_KeepsTheOfflineMessagesForLater()
    {
        var book = NewBook();
        book.AddOfflineMessage("juliet@im.example.com", "romeo@im.example.com", "Hi", null, null, null);
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        await SendAsync(juliet, "<presence><priority>-1</priority></presence>");

        Assert.HasCount(1, book.OfflineMessages());
        var delivered = await SendAsync(juliet, "<presence><priority>1</priority></presence>");
        StringAssert.Contains(delivered, "<body>Hi</body>");
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_ChatToAnAccountInTheBookWithNoStream_IsHeldAndDeliveredWhenItBecomesAvailable()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", "romeo@im.example.com", null, "both", null);
        var server = NewServer(book);
        var romeo = await OpenAsync(server, "romeo", "orchard");

        var answers = await SendAsync(romeo, "<message to='juliet@im.example.com' type='chat'><body>Wherefore art thou?</body></message>");

        Assert.AreEqual(string.Empty, answers);
        CollectionAssert.Contains(romeo.Log.Notes.ToList(), "A message from romeo@im.example.com/orchard was held for juliet@im.example.com, which has no available stream.");
        var held = book.OfflineMessages().Single();
        Assert.AreEqual("romeo@im.example.com/orchard", held.From);
        Assert.AreEqual("Wherefore art thou?", held.Body);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var delivered = await SendAsync(juliet, "<presence/>");
        StringAssert.StartsWith(delivered, "<message to=\"juliet@im.example.com\" type=\"chat\" from=\"romeo@im.example.com/orchard\" xmlns=\"jabber:client\"><body>Wherefore art thou?</body><delay from=\"im.example.com\" stamp=\"2026-09-29T08:00:00Z\"");
        await CloseAsync(romeo, juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_ChatToAnAccountNotInTheBook_IsStillServiceUnavailable()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", "romeo@im.example.com", null, null, null);
        var romeo = await OpenAsync(NewServer(book), "romeo", "orchard");

        var answers = await SendAsync(romeo, "<message to='nobody@im.example.com' type='chat' id='m1'><body>Hi</body></message>");

        StringAssert.Contains(answers, "<service-unavailable");
        Assert.IsEmpty(book.OfflineMessages());
        await CloseAsync(romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_ChatToAnAccountInTheBookWhoseOfflineMessagesAreFull_IsServiceUnavailable()
    {
        var book = NewBook();
        for (var held = 0; held < XmppAccountBook.MaxOfflineMessagesPerAccount; held++)
        {
            book.AddOfflineMessage("juliet@im.example.com", "romeo@im.example.com", "Hi", null, null, null);
        }

        var romeo = await OpenAsync(NewServer(book), "romeo", "orchard");

        var answers = await SendAsync(romeo, "<message to='juliet@im.example.com' type='chat' id='m1'><body>Hi</body></message>");

        StringAssert.Contains(answers, "<service-unavailable");
        await CloseAsync(romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_HeadlineToAnAccountInTheBookWithNoStream_IsDroppedNotHeld()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", "romeo@im.example.com", null, null, null);
        var romeo = await OpenAsync(NewServer(book), "romeo", "orchard");

        var answers = await SendAsync(romeo, "<message to='juliet@im.example.com' type='headline'><body>News</body></message>");

        Assert.AreEqual(string.Empty, answers);
        Assert.IsEmpty(book.OfflineMessages());
        await CloseAsync(romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_ChatToAnUnboundFullJidOfAnAccountInTheBook_IsServiceUnavailable()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", "romeo@im.example.com", null, null, null);
        var romeo = await OpenAsync(NewServer(book), "romeo", "orchard");

        var answers = await SendAsync(romeo, "<message to='juliet@im.example.com/balcony' type='chat' id='m1'><body>Hi</body></message>");

        StringAssert.Contains(answers, "<service-unavailable");
        await CloseAsync(romeo);
    }
}
