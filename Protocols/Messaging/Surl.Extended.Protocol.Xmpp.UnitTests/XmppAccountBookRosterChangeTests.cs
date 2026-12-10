using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp.UnitTests;

/// <summary>The roster changes a live exchange makes in the account book (ADR-0204 amendment, RFC 6121 2.3 and 3).</summary>
[TestClass]
public sealed class XmppAccountBookRosterChangeTests
{
    private const string Juliet = "juliet@im.example.com";

    private const string Romeo = "romeo@im.example.com";

    [TestMethod]
    public void ChangeRosterItem_ANewItem_IsAddedAtTheEndAndPublishedAsWritten()
    {
        var events = new RecordingPublisher();
        var book = new XmppAccountBook(new ManualTimeProvider()) { Events = events };
        book.AddRosterItem(Juliet, "nurse@im.example.com", null, null, null);

        var change = book.ChangeRosterItem(Juliet, Romeo, _ => new XmppRosterItem(Romeo, "Romeo", "none", []), 4);

        Assert.IsNull(change.Before);
        Assert.AreEqual("Romeo", change.After!.Name);
        CollectionAssert.AreEqual(new[] { "nurse@im.example.com", Romeo }, book.RosterOf(Juliet).Select(item => item.Contact).ToArray());
        var published = (StoreChangedEvent)events.Published.Last();
        Assert.AreEqual(StoreChange.Written, published.Change);
        Assert.AreEqual($"{Juliet} roster {Romeo}", published.Name);
        Assert.AreEqual(4, published.ExchangeId);
    }

    [TestMethod]
    public void ChangeRosterItem_AReplacedItem_KeepsItsPlace()
    {
        var book = new XmppAccountBook(new ManualTimeProvider());
        book.AddRosterItem(Juliet, Romeo, null, "both", null);
        book.AddRosterItem(Juliet, "nurse@im.example.com", null, null, null);

        var change = book.ChangeRosterItem(Juliet, "ROMEO@im.example.com", item => item! with { Name = "R" }, 1);

        Assert.AreEqual("both", change.Before!.Subscription);
        CollectionAssert.AreEqual(new[] { Romeo, "nurse@im.example.com" }, book.RosterOf(Juliet).Select(item => item.Contact).ToArray());
        Assert.AreEqual("R", book.RosterOf(Juliet)[0].Name);
    }

    [TestMethod]
    public void ChangeRosterItem_ARemovedItem_IsGoneAndPublishedAsDeleted()
    {
        var events = new RecordingPublisher();
        var book = new XmppAccountBook(new ManualTimeProvider()) { Events = events };
        book.AddRosterItem(Juliet, Romeo, null, null, null);

        var change = book.ChangeRosterItem(Juliet, Romeo, _ => null, 1);

        Assert.IsNotNull(change.Before);
        Assert.IsNull(change.After);
        Assert.IsEmpty(book.RosterOf(Juliet));
        Assert.AreEqual(StoreChange.Deleted, ((StoreChangedEvent)events.Published.Last()).Change);
    }

    [TestMethod]
    public void ChangeRosterItem_NothingToRemove_ChangesNothingAndMakesNoAccount()
    {
        var events = new RecordingPublisher();
        var book = new XmppAccountBook(new ManualTimeProvider()) { Events = events };

        var change = book.ChangeRosterItem(Juliet, Romeo, _ => null, 1);

        Assert.IsFalse(change.Refused);
        Assert.IsNull(change.Before);
        Assert.IsNull(change.After);
        Assert.IsEmpty(events.Published);
        Assert.IsFalse(book.TryHold(XmppJid.Parse(Juliet)!, System.Xml.Linq.XElement.Parse("<message xmlns='jabber:client'/>"), 1));
    }

    [TestMethod]
    public void ChangeRosterItem_AFullRoster_RefusesANewItemButReplacesAnOldOne()
    {
        var book = new XmppAccountBook(new ManualTimeProvider());
        for (var index = 0; index < XmppAccountBook.MaxRosterItemsPerAccount; index++)
        {
            book.AddRosterItem(Juliet, $"c{index}@im.example.com", null, null, null);
        }

        Assert.IsTrue(book.ChangeRosterItem(Juliet, Romeo, _ => new XmppRosterItem(Romeo, null, "none", []), 1).Refused);
        Assert.IsFalse(book.ChangeRosterItem(Juliet, "c0@im.example.com", item => item! with { Name = "x" }, 1).Refused);
        Assert.HasCount(XmppAccountBook.MaxRosterItemsPerAccount, book.RosterOf(Juliet));
    }

    [TestMethod]
    public void ChangeRosterItem_AFullBook_RefusesANewAccountButNotAKnownOne()
    {
        var book = new XmppAccountBook(new ManualTimeProvider());
        for (var index = 0; index < XmppAccountBook.MaxAccounts; index++)
        {
            book.AddRosterItem($"a{index}@im.example.com", Romeo, null, null, null);
        }

        Assert.IsTrue(book.ChangeRosterItem(Juliet, Romeo, _ => new XmppRosterItem(Romeo, null, "none", []), 1).Refused);
        Assert.IsFalse(book.ChangeRosterItem("a0@im.example.com", "x@im.example.com", _ => new XmppRosterItem("x@im.example.com", null, "none", []), 1).Refused);
    }

    [TestMethod]
    public void Reset_AndRestore_ForgetAndPutBackLiveChangesWithTheirPendingState()
    {
        var book = new XmppAccountBook(new ManualTimeProvider());
        book.ChangeRosterItem(Juliet, Romeo, _ => new XmppRosterItem(Romeo, null, "none", [], PendingOut: true), 1);
        var (restore, _) = book.TakeSnapshot();

        book.Reset();
        Assert.IsEmpty(book.RosterItems());
        restore();

        Assert.IsTrue(book.RosterOf(Juliet).Single().PendingOut);
    }

    private sealed class RecordingPublisher : ISurlEventPublisher
    {
        public List<SurlEvent> Published { get; } = [];

        public bool IsPublishingBytes => false;

        public void Publish(SurlEvent surlEvent) => Published.Add(surlEvent);
    }
}
