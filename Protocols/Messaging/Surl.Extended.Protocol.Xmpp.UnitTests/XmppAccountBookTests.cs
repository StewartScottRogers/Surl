using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp.UnitTests;

/// <summary>
/// The account book (ADR-0204): what it accepts and refuses, its replace-by-contact rule, its caps, reset, snapshot and
/// restore, and the store changes it publishes.
/// </summary>
[TestClass]
public sealed class XmppAccountBookTests
{
    private const string Juliet = "juliet@im.example.com";

    [TestMethod]
    public void AddRosterItem_ASecondItemForTheSameContact_ReplacesTheFirstInPlace()
    {
        var book = NewBook();
        book.AddRosterItem(Juliet, "romeo@im.example.com", "Romeo", "to", null);
        book.AddRosterItem(Juliet, "nurse@im.example.com", null, null, null);

        book.AddRosterItem("JULIET@im.example.com", "Romeo@IM.example.com", "Romeo M.", "both", ["Friends"]);

        var roster = book.RosterOf(Juliet);
        Assert.HasCount(2, roster);
        Assert.AreEqual("romeo@im.example.com", roster[0].Contact);
        Assert.AreEqual("Romeo M.", roster[0].Name);
        Assert.AreEqual("both", roster[0].Subscription);
        CollectionAssert.AreEqual(new[] { "Friends" }, roster[0].Groups.ToArray());
        Assert.AreEqual("none", roster[1].Subscription);
    }

    [TestMethod]
    [DataRow("juliet", "romeo@im.example.com", "none", "account")]
    [DataRow("im.example.com", "romeo@im.example.com", "none", "account")]
    [DataRow("juliet@im.example.com/balcony", "romeo@im.example.com", "none", "account")]
    [DataRow(Juliet, "romeo@im.example.com/orchard", "none", "contact")]
    [DataRow(Juliet, "not a jid@", "none", "contact")]
    [DataRow(Juliet, "romeo@im.example.com", "remove", "subscription")]
    public void AddRosterItem_AnArgumentARosterCannotHold_IsRefusedNamingIt(string account, string contact, string subscription, string argument)
    {
        var book = NewBook();

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => book.AddRosterItem(account, contact, null, subscription, null));

        Assert.AreEqual(argument, refusal.ParamName);
    }

    [TestMethod]
    public void AddRosterItem_AnEmptyGroupOrATooLongName_IsRefused()
    {
        var book = NewBook();

        var emptyGroup = Assert.ThrowsExactly<ArgumentException>(() => book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, [""]));
        var longName = Assert.ThrowsExactly<ArgumentException>(
            () => book.AddRosterItem(Juliet, "romeo@im.example.com", new string('n', XmppAccountBook.MaxTextLength + 1), null, null));
        var longGroup = Assert.ThrowsExactly<ArgumentException>(
            () => book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, [new string('g', XmppAccountBook.MaxTextLength + 1)]));

        Assert.AreEqual("groups", emptyGroup.ParamName);
        Assert.AreEqual("name", longName.ParamName);
        Assert.AreEqual("groups", longGroup.ParamName);
        Assert.IsEmpty(book.RosterItems());
    }

    [TestMethod]
    public void AddRosterItem_PastTheRosterCap_IsRefused()
    {
        var book = NewBook();
        for (var contact = 0; contact < XmppAccountBook.MaxRosterItemsPerAccount; contact++)
        {
            book.AddRosterItem(Juliet, $"c{contact}@im.example.com", null, null, null);
        }

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => book.AddRosterItem(Juliet, "extra@im.example.com", null, null, null));

        Assert.AreEqual("contact", refusal.ParamName);
        book.AddRosterItem(Juliet, "c0@im.example.com", "Replaced", null, null);
        Assert.HasCount(XmppAccountBook.MaxRosterItemsPerAccount, book.RosterOf(Juliet));
    }

    [TestMethod]
    public void AddRosterItem_PastTheAccountCap_IsRefused()
    {
        var book = NewBook();
        for (var account = 0; account < XmppAccountBook.MaxAccounts; account++)
        {
            book.AddRosterItem($"a{account}@im.example.com", "romeo@im.example.com", null, null, null);
        }

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => book.AddRosterItem("extra@im.example.com", "romeo@im.example.com", null, null, null));

        Assert.AreEqual("account", refusal.ParamName);
    }

    [TestMethod]
    public void AddOfflineMessage_WithNoStampOrType_IsAChatStampedByTheClockAndNumberedInOrder()
    {
        var book = NewBook();

        var first = book.AddOfflineMessage(Juliet, "romeo@im.example.com", "One <&> two", null, "Re: balcony", null);
        var second = book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Three", "normal", null, null);

        Assert.AreEqual("offline-1", first.Id);
        Assert.AreEqual("offline-2", second.Id);
        Assert.AreEqual("chat", first.Type);
        Assert.AreEqual(
            "<message from=\"romeo@im.example.com\" to=\"juliet@im.example.com\" type=\"chat\" xmlns=\"jabber:client\">" +
            "<subject>Re: balcony</subject><body>One &lt;&amp;&gt; two</body>" +
            "<delay from=\"im.example.com\" stamp=\"2026-09-29T08:00:00Z\" xmlns=\"urn:xmpp:delay\" /></message>",
            first.Stanza);
        Assert.AreEqual("One <&> two", first.Body);
        Assert.AreEqual("normal", second.Type);
    }

    [TestMethod]
    [DataRow("juliet", "romeo@im.example.com", "chat", "account")]
    [DataRow(Juliet, "not a jid@", "chat", "from")]
    [DataRow(Juliet, "romeo@im.example.com", "headline", "type")]
    public void AddOfflineMessage_AnArgumentItCannotHold_IsRefusedNamingIt(string account, string from, string type, string argument)
    {
        var book = NewBook();

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => book.AddOfflineMessage(account, from, "Hi", type, null, null));

        Assert.AreEqual(argument, refusal.ParamName);
    }

    [TestMethod]
    public void AddOfflineMessage_ATooLongBodyOrSubject_IsRefused()
    {
        var book = NewBook();
        var tooLong = new string('x', XmppAccountBook.MaxTextLength + 1);

        var body = Assert.ThrowsExactly<ArgumentException>(() => book.AddOfflineMessage(Juliet, "romeo@im.example.com", tooLong, null, null, null));
        var subject = Assert.ThrowsExactly<ArgumentException>(() => book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Hi", null, tooLong, null));

        Assert.AreEqual("body", body.ParamName);
        Assert.AreEqual("subject", subject.ParamName);
    }

    [TestMethod]
    public void AddOfflineMessage_PastTheMessageCap_IsRefused()
    {
        var book = NewBook();
        for (var held = 0; held < XmppAccountBook.MaxOfflineMessagesPerAccount; held++)
        {
            book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Hi", null, null, null);
        }

        var refusal = Assert.ThrowsExactly<ArgumentException>(() => book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Hi", null, null, null));

        Assert.AreEqual("account", refusal.ParamName);
    }

    [TestMethod]
    public void OfflineMessagesAndRosterItems_OfSeveralAccounts_ListEveryOne()
    {
        var book = NewBook();
        book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, null);
        book.AddOfflineMessage("romeo@im.example.com", "juliet@im.example.com", "Hi", null, null, null);

        Assert.HasCount(1, book.RosterItems());
        Assert.AreEqual(Juliet, book.RosterItems()[0].Account);
        Assert.AreEqual("romeo@im.example.com", book.OfflineMessages().Single().Account);
        Assert.IsEmpty(book.RosterOf("nobody@im.example.com"));
    }

    [TestMethod]
    public void Reset_ForgetsEverythingAndRestartsTheMessageNumbers()
    {
        var book = NewBook();
        book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, null);
        book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Hi", null, null, null);

        book.Reset();

        Assert.IsEmpty(book.RosterItems());
        Assert.IsEmpty(book.OfflineMessages());
        Assert.AreEqual("offline-1", book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Again", null, null, null).Id);
    }

    [TestMethod]
    public void TakeSnapshot_ThenRestore_PutsBackWhatWasHeldAndDropsWhatCameAfter()
    {
        var book = NewBook();
        book.AddRosterItem(Juliet, "romeo@im.example.com", "Romeo", "both", null);
        book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Hi", null, null, null);
        var (restore, byteCount) = book.TakeSnapshot();
        book.AddRosterItem(Juliet, "nurse@im.example.com", null, null, null);
        book.AddOfflineMessage(Juliet, "nurse@im.example.com", "Later", null, null, null);
        book.Reset();

        restore();

        Assert.IsGreaterThan(0, byteCount);
        Assert.HasCount(1, book.RosterOf(Juliet));
        Assert.AreEqual("Hi", book.OfflineMessages().Single().Body);
        Assert.AreEqual("offline-2", book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Next", null, null, null).Id);
    }

    [TestMethod]
    public void Changes_AreEachPublishedAsAStoreChangeOfTheXmppStore()
    {
        var events = new RecordingPublisher();
        var book = new XmppAccountBook(new ManualTimeProvider()) { Events = events };

        book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, null);
        var seeded = book.AddOfflineMessage(Juliet, "romeo@im.example.com", "Hi", null, null, null);
        Assert.IsTrue(book.TryHold(XmppJid.Parse(Juliet)!, System.Xml.Linq.XElement.Parse("<message xmlns='jabber:client' from='nurse@im.example.com/x' type='chat'><body>Live</body></message>"), 7));
        book.TakeOffline(Juliet, 9);

        var changes = events.Published.OfType<StoreChangedEvent>().ToList();
        Assert.HasCount(5, changes);
        Assert.IsTrue(changes.All(change => change.Store == new StoreName("xmpp")));
        CollectionAssert.AreEqual(
            new StoreChangeName[] { StoreChange.Seeded, StoreChange.Seeded, StoreChange.Enqueued, StoreChange.Delivered, StoreChange.Delivered },
            changes.Select(change => change.Change).ToArray());
        Assert.AreEqual("juliet@im.example.com roster romeo@im.example.com", changes[0].Name);
        Assert.AreEqual($"juliet@im.example.com {seeded.Id}", changes[1].Name);
        Assert.AreEqual(7, changes[2].ExchangeId);
        Assert.AreEqual(9, changes[3].ExchangeId);
    }

    [TestMethod]
    public void TryHold_AMessageWithNoTypeFromOrBody_IsHeldAsANormalMessageWithEmptyBody()
    {
        var book = NewBook();
        book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, null);

        var isHeld = book.TryHold(XmppJid.Parse(Juliet)!, System.Xml.Linq.XElement.Parse("<message xmlns='jabber:client'/>"), 1);

        Assert.IsTrue(isHeld);
        var message = book.OfflineMessages().Single();
        Assert.AreEqual(("normal", string.Empty, string.Empty), (message.Type, message.Body, message.From));
    }

    [TestMethod]
    public void TryHold_AnAccountNotInTheBook_IsNotHeldAndIsNotMadeToExist()
    {
        var book = NewBook();

        var isHeld = book.TryHold(XmppJid.Parse(Juliet)!, System.Xml.Linq.XElement.Parse("<message xmlns='jabber:client'/>"), 1);

        Assert.IsFalse(isHeld);
        Assert.IsEmpty(book.OfflineMessages());
        Assert.IsEmpty(book.RosterOf(Juliet));
    }

    [TestMethod]
    public void TakeOffline_ForAnAccountWithNothingHeld_IsEmpty()
    {
        var book = NewBook();
        book.AddRosterItem(Juliet, "romeo@im.example.com", null, null, null);

        Assert.IsEmpty(book.TakeOffline(Juliet, 1));
        Assert.IsEmpty(book.TakeOffline("nobody@im.example.com", 1));
    }

    private static XmppAccountBook NewBook() => new(new ManualTimeProvider());

    private sealed class RecordingPublisher : ISurlEventPublisher
    {
        public List<SurlEvent> Published { get; } = [];

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent) => Published.Add(surlEvent);
    }
}
