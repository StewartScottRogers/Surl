using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp.UnitTests;

/// <summary>
/// A client's own roster set, roster pushes and presence routed by the roster (ADR-0204 amendment), driven through one
/// server with several streams. The expected stanzas are written by hand from RFC 6121 2.1.6 and 2.3.2 (push and set),
/// 2.5 (removal) and 3.1 to 3.4 (subscription), with the server's stamps of 3.1.2 and 4.6.
/// </summary>
public sealed partial class XmppStanzaRouterTests
{
    private const string RosterGet = "<iq id='g' type='get'><query xmlns='jabber:iq:roster'/></iq>";

    private const string RomeoBare = "romeo@im.example.com";

    private static string RosterSetOf(string item, string id = "s1") => $"<iq id='{id}' type='set'><query xmlns='jabber:iq:roster'>{item}</query></iq>";

    private static string ResultTo(string fullJid, string id) => $"<iq type='result' to='{fullJid}' id='{id}'/>";

    private static string PushTo(string fullJid, int number, string item) =>
        $"<iq type='set' to='{fullJid}' id='roster-push-{number}'><query xmlns='jabber:iq:roster'>{item}</query></iq>";

    [TestMethod]
    public async Task AnswerAsync_RosterSetOfANewItem_IsHeldPushedToInterestedStreamsAndAnsweredEmpty()
    {
        var book = NewBook();
        var server = NewServer(book);
        var balcony = await OpenAsync(server, "juliet", "balcony");
        var chamber = await OpenAsync(server, "juliet", "chamber");
        var garden = await OpenAsync(server, "juliet", "garden");
        await SendAsync(balcony, RosterGet);
        await SendAsync(chamber, RosterGet);

        var answers = await SendAsync(balcony, RosterSetOf($"<item jid='{RomeoBare}' name='Romeo'><group>Friends</group><group>Friends</group></item>"));

        const string Item = "<item jid='romeo@im.example.com' name='Romeo' subscription='none'><group>Friends</group></item>";
        Assert.AreEqual(PushTo(balcony.FullJid, 1, Item) + ResultTo(balcony.FullJid, "s1"), answers);
        Assert.AreEqual(PushTo(chamber.FullJid, 2, Item), Received(chamber));
        Assert.AreEqual(string.Empty, Received(garden));
        var held = book.RosterOf("juliet@im.example.com").Single();
        Assert.AreEqual(("none", "Romeo"), (held.Subscription, held.Name));
        CollectionAssert.AreEqual(new[] { "Friends" }, held.Groups.ToArray());
        await CloseAsync(balcony, chamber, garden);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetOfAnItemAlreadyThere_ReplacesNameAndGroupsAndKeepsTheSubscription()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, "Romeo", "both", ["Friends"]);
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");
        await SendAsync(juliet, RosterGet);

        var answers = await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' subscription='none'/>"));

        Assert.AreEqual(PushTo(juliet.FullJid, 1, "<item jid='romeo@im.example.com' subscription='both'/>") + ResultTo(juliet.FullJid, "s1"), answers);
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetThatChangesNothingShown_StillAnswersEmpty()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, null, null);
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        var answers = await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' name=''/>"));

        Assert.AreEqual(ResultTo(juliet.FullJid, "s1"), answers);
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetRemove_DeletesTheItemPushesItAndCancelsBothSubscriptions()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, "both", null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(romeo, "<presence/>");
        await SendAsync(juliet, RosterGet);
        Received(romeo);

        var answers = await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' subscription='remove'/>"));

        Assert.AreEqual(PushTo(juliet.FullJid, 1, "<item jid='romeo@im.example.com' subscription='remove'/>") + ResultTo(juliet.FullJid, "s1"), answers);
        Assert.IsEmpty(book.RosterOf("juliet@im.example.com"));
        var told = Received(romeo);
        StringAssert.Contains(told, "type=\"unsubscribe\" from=\"juliet@im.example.com\" to=\"romeo@im.example.com\"");
        StringAssert.Contains(told, "type=\"unsubscribed\" from=\"juliet@im.example.com\" to=\"romeo@im.example.com\"");
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetRemoveOfAContactWithSubscriptionNone_TellsTheContactNothing()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, null, null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(romeo, "<presence/>");

        await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' subscription='remove'/>"));

        Assert.AreEqual(string.Empty, Received(romeo));
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetRemoveOfAContactNotThere_IsItemNotFound()
    {
        var juliet = await OpenAsync(NewServer(), "juliet", "balcony");

        var answers = await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' subscription='remove'/>"));

        StringAssert.Contains(answers, "<error type=\"cancel\"><item-not-found");
        await CloseAsync(juliet);
    }

    [TestMethod]
    [DataRow("<item jid='romeo@im.example.com'/><item jid='nurse@im.example.com'/>", "bad-request", "modify")]
    [DataRow("", "bad-request", "modify")]
    [DataRow("<item name='Romeo'/>", "bad-request", "modify")]
    [DataRow("<other jid='romeo@im.example.com'/>", "bad-request", "modify")]
    [DataRow("<item jid='@@'/>", "jid-malformed", "modify")]
    [DataRow("<item jid='romeo@im.example.com/orchard'/>", "jid-malformed", "modify")]
    [DataRow("<item jid='romeo@im.example.com'><group/></item>", "not-acceptable", "modify")]
    public async Task AnswerAsync_RosterSetThatIsNotAnItem_IsRefusedAndChangesNothing(string items, string condition, string type)
    {
        var book = NewBook();
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        var answers = await SendAsync(juliet, RosterSetOf(items));

        StringAssert.Contains(answers, $"<error type=\"{type}\"><{condition}");
        Assert.IsEmpty(book.RosterOf("juliet@im.example.com"));
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetWithATooLongName_IsNotAcceptable()
    {
        var juliet = await OpenAsync(NewServer(), "juliet", "balcony", ExchangeLimits.Default with { MaxMessageBytes = 1024 * 1024 });

        var answers = await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' name='{new string('n', XmppAccountBook.MaxTextLength + 1)}'/>"));

        StringAssert.Contains(answers, "<not-acceptable");
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetOfAnotherAccount_IsForbidden()
    {
        var book = NewBook();
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        var answers = await SendAsync(juliet, $"<iq id='s2' type='set' to='{RomeoBare}'><query xmlns='jabber:iq:roster'><item jid='nurse@im.example.com'/></query></iq>");

        StringAssert.Contains(answers, "<error type=\"cancel\"><forbidden");
        Assert.IsEmpty(book.RosterOf(RomeoBare));
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetToOnesOwnBareJid_IsAnsweredLikeOneWithNoTo()
    {
        var juliet = await OpenAsync(NewServer(), "juliet", "balcony");

        var answers = await SendAsync(juliet, $"<iq id='s3' type='set' to='juliet@im.example.com'><query xmlns='jabber:iq:roster'><item jid='{RomeoBare}'/></query></iq>");

        Assert.AreEqual($"<iq type='result' from='juliet@im.example.com' to='{juliet.FullJid}' id='s3'/>", answers);
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterSetWhenTheRosterIsFull_IsResourceConstraint()
    {
        var book = NewBook();
        for (var index = 0; index < XmppAccountBook.MaxRosterItemsPerAccount; index++)
        {
            book.AddRosterItem("juliet@im.example.com", $"c{index}@im.example.com", null, null, null);
        }

        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        var answers = await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}'/>"));

        StringAssert.Contains(answers, "<error type=\"wait\"><resource-constraint");
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_DirectedPresenceToABareJid_GoesToEveryPresentStreamOfTheAccountWithFromStamped()
    {
        var server = NewServer();
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var orchard = await OpenAsync(server, "romeo", "orchard");
        var study = await OpenAsync(server, "romeo", "study");
        var silent = await OpenAsync(server, "romeo", "silent");
        await SendAsync(orchard, "<presence/>");
        await SendAsync(study, "<presence/>");

        var answers = await SendAsync(juliet, $"<presence to='{RomeoBare}'><show>away</show></presence>");

        const string Shown = "<presence to=\"romeo@im.example.com\" from=\"juliet@im.example.com/balcony\" xmlns=\"jabber:client\"><show>away</show></presence>";
        Assert.AreEqual(string.Empty, answers);
        Assert.AreEqual(Shown, Received(orchard));
        Assert.AreEqual(Shown, Received(study));
        Assert.AreEqual(string.Empty, Received(silent));
        await CloseAsync(juliet, orchard, study, silent);
    }

    [TestMethod]
    public async Task AnswerAsync_DirectedPresenceToAFullJid_GoesToThatStreamOnlyAndUnavailableToo()
    {
        var server = NewServer();
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var orchard = await OpenAsync(server, "romeo", "orchard");
        var study = await OpenAsync(server, "romeo", "study");
        await SendAsync(orchard, "<presence/>");
        await SendAsync(study, "<presence/>");

        await SendAsync(juliet, "<presence to='romeo@im.example.com/study' type='unavailable'/>");

        Assert.AreEqual(string.Empty, Received(orchard));
        Assert.AreEqual("<presence to=\"romeo@im.example.com/study\" type=\"unavailable\" from=\"juliet@im.example.com/balcony\" xmlns=\"jabber:client\" />", Received(study));
        await CloseAsync(juliet, orchard, study);
    }

    [TestMethod]
    [DataRow("<presence to='romeo@im.example.com/nowhere'/>")]
    [DataRow("<presence to='romeo@im.example.com/orchard'/>")]
    [DataRow("<presence to='nobody@im.example.com'/>")]
    [DataRow("<presence to='im.example.com'/>")]
    [DataRow("<presence to='romeo@im.example.com' type='probe'/>")]
    [DataRow("<presence to='romeo@im.example.com' type='error'/>")]
    public async Task AnswerAsync_DirectedPresenceNobodyCanBeShown_IsDropped(string presence)
    {
        var server = NewServer();
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var orchard = await OpenAsync(server, "romeo", "orchard");

        var answers = await SendAsync(juliet, presence);

        Assert.AreEqual(string.Empty, answers);
        Assert.AreEqual(string.Empty, Received(orchard));
        await CloseAsync(juliet, orchard);
    }

    [TestMethod]
    [DataRow("subscribe")]
    [DataRow("subscribed")]
    [DataRow("unsubscribe")]
    [DataRow("unsubscribed")]
    public async Task AnswerAsync_SubscriptionPresenceToTheServerOrToOneself_IsDropped(string type)
    {
        var book = NewBook();
        var juliet = await OpenAsync(NewServer(book), "juliet", "balcony");

        Assert.AreEqual(string.Empty, await SendAsync(juliet, $"<presence to='im.example.com' type='{type}'/>"));
        Assert.AreEqual(string.Empty, await SendAsync(juliet, $"<presence to='juliet@im.example.com/other' type='{type}'/>"));

        Assert.IsEmpty(book.RosterItems());
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_SubscribeThenSubscribed_MovesBothRostersThroughRfc6121Section3()
    {
        var book = NewBook();
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(juliet, RosterGet);
        await SendAsync(romeo, RosterGet);
        await SendAsync(romeo, "<presence/>");
        await SendAsync(juliet, "<presence/>");

        var asked = await SendAsync(juliet, $"<presence to='{RomeoBare}/orchard' type='subscribe' id='p1'><status>Please</status></presence>");

        Assert.AreEqual(PushTo(juliet.FullJid, 1, "<item jid='romeo@im.example.com' subscription='none' ask='subscribe'/>"), asked);
        Assert.AreEqual(
            "<presence to=\"romeo@im.example.com\" type=\"subscribe\" id=\"p1\" from=\"juliet@im.example.com\" xmlns=\"jabber:client\"><status>Please</status></presence>",
            Received(romeo));
        Assert.AreEqual("<iq type='result' to='romeo@im.example.com/orchard' id='g2'><query xmlns='jabber:iq:roster'/></iq>".Replace("g2", "g3"), (await SendAsync(romeo, RosterGet.Replace("'g'", "'g3'"))));

        var approved = await SendAsync(romeo, $"<presence to='{"juliet@im.example.com"}' type='subscribed'/>");

        Assert.AreEqual(PushTo(romeo.FullJid, 2, "<item jid='juliet@im.example.com' subscription='from'/>"), approved);
        Assert.AreEqual(
            PushTo(juliet.FullJid, 3, "<item jid='romeo@im.example.com' subscription='to'/>") +
            "<presence to=\"juliet@im.example.com\" type=\"subscribed\" from=\"romeo@im.example.com\" xmlns=\"jabber:client\" />",
            Received(juliet));
        Assert.AreEqual(("to", false), (book.RosterOf("juliet@im.example.com").Single().Subscription, book.RosterOf("juliet@im.example.com").Single().PendingOut));
        Assert.AreEqual(("from", false), (book.RosterOf(RomeoBare).Single().Subscription, book.RosterOf(RomeoBare).Single().PendingIn));
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_SubscribedAfterTheRequestersItemWasRemoved_PutsTheApproverBackOnItsRoster()
    {
        var book = NewBook();
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='subscribe'/>");
        await SendAsync(juliet, RosterSetOf($"<item jid='{RomeoBare}' subscription='remove'/>"));

        await SendAsync(romeo, "<presence to='juliet@im.example.com' type='subscribed'/>");

        Assert.AreEqual("to", book.RosterOf("juliet@im.example.com").Single().Subscription);
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_SubscriptionBothWays_EndsAsBoth()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, "from", null);
        book.AddRosterItem(RomeoBare, "juliet@im.example.com", null, "to", null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(romeo, "<presence/>");
        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='subscribe'/>");

        await SendAsync(romeo, "<presence to='juliet@im.example.com' type='subscribed'/>");

        Assert.AreEqual("both", book.RosterOf("juliet@im.example.com").Single().Subscription);
        Assert.AreEqual("both", book.RosterOf(RomeoBare).Single().Subscription);
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_SubscribedWithNoRequestWaiting_IsDroppedAndChangesNothing()
    {
        var book = NewBook();
        book.AddRosterItem(RomeoBare, "juliet@im.example.com", null, null, null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(juliet, "<presence/>");

        await SendAsync(romeo, "<presence to='juliet@im.example.com' type='subscribed'/>");

        Assert.AreEqual(string.Empty, Received(juliet));
        Assert.AreEqual("none", book.RosterOf(RomeoBare).Single().Subscription);
        CollectionAssert.Contains(romeo.Log.Notes.ToList(), "A subscribed from romeo@im.example.com to juliet@im.example.com was dropped: juliet@im.example.com has no request waiting.");
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_SubscribedByAnAccountWithNoRosterAtAll_IsDroppedAndMakesNoRoster()
    {
        var book = NewBook();
        var romeo = await OpenAsync(NewServer(book), "romeo", "orchard");

        await SendAsync(romeo, "<presence to='juliet@im.example.com' type='subscribed'/>");

        Assert.IsEmpty(book.RosterItems());
        await CloseAsync(romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_SubscribeToAnAccountWithNoStream_IsKeptAndDeliveredWhenItBecomesAvailable()
    {
        var book = NewBook();
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='subscribe'/>");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(romeo, RosterGet);

        var answers = await SendAsync(romeo, "<presence/>");

        Assert.AreEqual("<presence type=\"subscribe\" from=\"juliet@im.example.com\" to=\"romeo@im.example.com\" xmlns=\"jabber:client\" />", answers);
        Assert.IsTrue(book.RosterOf(RomeoBare).Single().PendingIn);
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_RosterGetWhileARequestIsWaiting_DoesNotShowTheRequestersAsAnItem()
    {
        var book = NewBook();
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='subscribe'/>");
        var romeo = await OpenAsync(server, "romeo", "orchard");

        var answers = await SendAsync(romeo, RosterGet);

        Assert.AreEqual("<iq type='result' to='romeo@im.example.com/orchard' id='g'><query xmlns='jabber:iq:roster'/></iq>", answers);
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_Unsubscribe_CancelsTheSendersSubscriptionAndTellsTheContact()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, "both", null);
        book.AddRosterItem(RomeoBare, "juliet@im.example.com", null, "both", null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(romeo, "<presence/>");
        await SendAsync(juliet, RosterGet);

        var answers = await SendAsync(juliet, $"<presence to='{RomeoBare}' type='unsubscribe'/>");

        Assert.AreEqual(PushTo(juliet.FullJid, 1, "<item jid='romeo@im.example.com' subscription='from'/>"), answers);
        Assert.AreEqual("<presence to=\"romeo@im.example.com\" type=\"unsubscribe\" from=\"juliet@im.example.com\" xmlns=\"jabber:client\" />", Received(romeo));
        Assert.AreEqual("from", book.RosterOf("juliet@im.example.com").Single().Subscription);
        Assert.AreEqual("to", book.RosterOf(RomeoBare).Single().Subscription);
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_UnsubscribeWhileTheOtherSideOnlyAskedToSubscribe_LeavesNoItemBehind()
    {
        var book = NewBook();
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        await SendAsync(juliet, RosterGet);
        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='subscribe'/>");

        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='unsubscribe'/>");

        Assert.IsEmpty(book.RosterOf(RomeoBare));
        Assert.AreEqual(("none", false), (book.RosterOf("juliet@im.example.com").Single().Subscription, book.RosterOf("juliet@im.example.com").Single().PendingOut));
        await CloseAsync(juliet);
    }

    [TestMethod]
    public async Task AnswerAsync_Unsubscribed_CancelsTheContactsSubscriptionAndTellsIt()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, "to", null);
        book.AddRosterItem(RomeoBare, "juliet@im.example.com", null, "from", null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(juliet, "<presence/>");
        await SendAsync(juliet, RosterGet);
        await SendAsync(romeo, RosterGet);

        var answers = await SendAsync(romeo, "<presence to='juliet@im.example.com' type='unsubscribed'/>");

        Assert.AreEqual(PushTo(romeo.FullJid, 1, "<item jid='juliet@im.example.com' subscription='none'/>"), answers);
        Assert.AreEqual(
            PushTo(juliet.FullJid, 2, "<item jid='romeo@im.example.com' subscription='none'/>") +
            "<presence to=\"juliet@im.example.com\" type=\"unsubscribed\" from=\"romeo@im.example.com\" xmlns=\"jabber:client\" />",
            Received(juliet));
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_UnsubscribedAnsweringARequest_DeniesItAndLeavesNoItemBehind()
    {
        var book = NewBook();
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        await SendAsync(juliet, $"<presence to='{RomeoBare}' type='subscribe'/>");

        await SendAsync(romeo, "<presence to='juliet@im.example.com' type='unsubscribed'/>");

        Assert.IsEmpty(book.RosterOf(RomeoBare));
        Assert.IsFalse(book.RosterOf("juliet@im.example.com").Single().PendingOut);
        await CloseAsync(juliet, romeo);
    }

    [TestMethod]
    public async Task AnswerAsync_UndirectedPresence_GoesToContactsWhoMaySeeItAndUnavailableToo()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, "from", null);
        book.AddRosterItem("juliet@im.example.com", "nurse@im.example.com", null, "to", null);
        var server = NewServer(book);
        var juliet = await OpenAsync(server, "juliet", "balcony");
        var romeo = await OpenAsync(server, "romeo", "orchard");
        var nurse = await OpenAsync(server, "nurse", "kitchen");
        await SendAsync(romeo, "<presence/>");
        await SendAsync(nurse, "<presence/>");
        Received(juliet);

        await SendAsync(juliet, "<presence><show>dnd</show></presence>");
        await SendAsync(juliet, "<presence type='unavailable'/>");

        Assert.AreEqual(
            "<presence from=\"juliet@im.example.com/balcony\" xmlns=\"jabber:client\"><show>dnd</show></presence>" +
            "<presence type=\"unavailable\" from=\"juliet@im.example.com/balcony\" xmlns=\"jabber:client\" />",
            Received(romeo));
        Assert.AreEqual(string.Empty, Received(nurse));
        await CloseAsync(juliet, romeo, nurse);
    }

    [TestMethod]
    public async Task AnswerAsync_FirstAvailablePresence_ShowsTheContactsSubscribedToTheirPresence()
    {
        var book = NewBook();
        book.AddRosterItem("juliet@im.example.com", RomeoBare, null, "both", null);
        book.AddRosterItem("juliet@im.example.com", "nurse@im.example.com", null, "from", null);
        var server = NewServer(book);
        var romeo = await OpenAsync(server, "romeo", "orchard");
        var nurse = await OpenAsync(server, "nurse", "kitchen");
        await SendAsync(romeo, "<presence><show>chat</show></presence>");
        await SendAsync(nurse, "<presence/>");
        var juliet = await OpenAsync(server, "juliet", "balcony");

        var first = await SendAsync(juliet, "<presence/>");
        var second = await SendAsync(juliet, "<presence/>");

        Assert.AreEqual("<presence from=\"romeo@im.example.com/orchard\" xmlns=\"jabber:client\"><show>chat</show></presence>", first);
        Assert.AreEqual(string.Empty, second);
        await CloseAsync(romeo, nurse, juliet);
    }
}
