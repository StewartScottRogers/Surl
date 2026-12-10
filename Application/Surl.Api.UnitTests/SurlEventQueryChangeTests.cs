using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2492: SurlEventQuery.Change filters events and exchanges by store-change name (ADR-0200, decision 6).
[TestClass]
public sealed class SurlEventQueryChangeTests
{
    private static readonly StoreName Calendar = new("calendar");

    private static StoreChangedEvent Publish(StoreName store, StoreChangeName change, long sequence) =>
        new(store, change, "x", null, null) { Sequence = sequence, At = DateTimeOffset.UnixEpoch };

    [TestMethod]
    public void Matches_ChangeWithAStoreName_FindsExactlyTheOneMatchingEvent()
    {
        StoreChangedEvent[] published =
        [
            Publish(StoreName.Mail, StoreChange.Seeded, 1),
            Publish(StoreName.Mail, StoreChange.Reset, 2),
            Publish(Calendar, StoreChange.Seeded, 3),
            Publish(Calendar, StoreChange.Reset, 4),
        ];
        var query = new SurlEventQuery { StoreName = Calendar, Change = StoreChange.Seeded };

        var found = published.Where(e => SurlEventFacts.Matches(e, null, query)).ToArray();

        Assert.HasCount(1, found);
        Assert.AreEqual(3, found[0].Sequence);
    }

    [TestMethod]
    public void Matches_ChangeSetAndAnEventThatIsNotAStoreChange_DoesNotMatch()
    {
        var query = new SurlEventQuery { Change = StoreChange.Seeded };

        Assert.IsFalse(SurlEventFacts.Matches(new ExchangeEndedEvent(1, 0, 0) { Sequence = 1, At = DateTimeOffset.UnixEpoch }, null, query));
        Assert.IsFalse(SurlEventFacts.Matches(Publish(Calendar, StoreChange.Reset, 1), null, query));
        Assert.IsTrue(SurlEventFacts.Matches(Publish(Calendar, new StoreChangeName("event_moved"), 1), null, new SurlEventQuery()));
        Assert.IsTrue(SurlEventFacts.Matches(Publish(Calendar, new StoreChangeName("event_moved"), 1), null, new SurlEventQuery { Change = new StoreChangeName("event_moved") }));
    }

    [TestMethod]
    public void Matches_ChangeOnAnExchange_MatchesOnlyWhenOneOfItsStoreChangesMatches()
    {
        var exchange = SurlEventFactsTests.SmtpExchange();
        exchange.Note(Publish(StoreName.Mail, StoreChange.Delivered, 1));

        Assert.IsTrue(exchange.Matches(new SurlEventQuery { Change = StoreChange.Delivered }));
        Assert.IsFalse(exchange.Matches(new SurlEventQuery { Change = StoreChange.Reset }));
        Assert.IsTrue(exchange.Matches(new SurlEventQuery()));
    }
}
