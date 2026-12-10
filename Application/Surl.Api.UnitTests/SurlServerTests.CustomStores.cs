using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2476: a test registers its own store beside the built-in ones through SurlServerOptions.Stores (ADR-0200, decision 4).
public sealed partial class SurlServerTests
{
    private static readonly StoreName Calendar = new("calendar");

    private static SurlStoreRegistration CalendarRegistration(CalendarStore store) => new(Calendar, _ => store);

    [TestMethod]
    public async Task StartAsync_ACalendarStoreAndAServerThatTakesIt_ShareOneStoreWithTheTest()
    {
        var seams = new ApiTestSeams();
        var calendar = new CalendarStore();
        CalendarServer? server = null;
        var options = StoreOptions("cal://127.0.0.1:0");
        options.Stores.Add(CalendarRegistration(calendar));
        options.ProtocolServers.Add(new SurlProtocolServer("cal", services => server = new CalendarServer(services.GetStore<CalendarStore>())));

        await using var running = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        server!.Store.Titles.Add("standup");

        Assert.AreSame(calendar, server.Store);
        CollectionAssert.AreEqual(new[] { "standup" }, calendar.Titles);
    }

    [TestMethod]
    public async Task ResetAsync_TheCalendarAlone_ResetsOnlyItAndLeavesMailAndFiles()
    {
        var seams = new ApiTestSeams();
        var calendar = new CalendarStore();
        var options = StoreOptions(Http);
        options.Stores.Add(CalendarRegistration(calendar));
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        await server.Mail.DeliverAsync("alice@x", Encoding.ASCII.GetBytes(SeededMail), TestContext.CancellationToken);
        calendar.Titles.Add("standup");

        await server.ResetAsync([Calendar], TestContext.CancellationToken);
        var page = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, TestContext.CancellationToken);

        Assert.IsEmpty(calendar.Titles);
        Assert.HasCount(1, page.Messages);
    }

    [TestMethod]
    public async Task SnapshotAndRestoreAsync_TheCalendarBesideMail_RoundTripBoth()
    {
        var seams = new ApiTestSeams();
        var calendar = new CalendarStore();
        var options = StoreOptions(Http);
        options.Stores.Add(CalendarRegistration(calendar));
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        await server.Mail.DeliverAsync("alice@x", Encoding.ASCII.GetBytes(SeededMail), token);
        calendar.Titles.Add("standup");
        StoreName[] both = [Calendar, StoreName.Mail];

        var snapshot = await server.SnapshotAsync(both, token);
        await server.ResetAsync(both, token);
        var emptied = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, token);
        await server.RestoreAsync(snapshot, both, token);
        var restored = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, token);

        CollectionAssert.AreEquivalent(both, snapshot.StoreNames.ToArray());
        Assert.IsEmpty(emptied.Messages);
        Assert.HasCount(1, restored.Messages);
        CollectionAssert.AreEqual(new[] { "standup" }, calendar.Titles);
    }

    [TestMethod]
    public async Task StartAsync_ANullStore_ThrowsArgumentExceptionNamingOptions()
    {
        var options = StoreOptions(Http);
        options.Stores.Add(null!);

        var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual("options", exception.ParamName);
    }

    [TestMethod]
    public async Task StartAsync_ARefusedStoreRegistration_ThrowsArgumentExceptionWithTheCompositionsTextAndBindsNothing()
    {
        (string Case, SurlStoreRegistration[] Stores, string Message)[] refusals =
        [
            ("built-in", [new(StoreName.Mail, _ => new CalendarStore(StoreName.Mail))], "The store name 'mail' is a built-in store's."),
            ("twice", [new(Calendar, _ => new CalendarStore()), new(Calendar, _ => new CalendarStore())], "The store 'calendar' is registered twice."),
            ("unknown dependency", [new(Calendar, _ => new CalendarStore(Calendar, new StoreName("nope")))], "The store 'calendar' depends on 'nope', which no store registers."),
            ("other name", [new(Calendar, _ => new CalendarStore(new StoreName("notes")))], "The store 'calendar' was created with the name 'notes'."),
        ];
        foreach (var (refusalCase, stores, message) in refusals)
        {
            var seams = new ApiTestSeams();
            var options = StoreOptions(Http);
            foreach (var store in stores)
            {
                options.Stores.Add(store);
            }

            var exception = await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken));

            Assert.AreEqual("options", exception.ParamName, refusalCase);
            StringAssert.StartsWith(exception.Message, message, refusalCase);
            Assert.AreEqual(0, seams.ListenerFactory.StartedListenerCount, refusalCase);
        }
    }

    [TestMethod]
    public async Task StartAsync_AStoreAndAnUnrelatedRefusal_StaysASurlServerStartException()
    {
        var options = StoreOptions("nosuch://127.0.0.1:0");
        options.Stores.Add(CalendarRegistration(new CalendarStore()));

        await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ProtocolServicesGetStore_NoStoreOfTheType_ThrowsInvalidOperationException()
    {
        var options = StoreOptions("cal://127.0.0.1:0");
        options.ProtocolServers.Add(new SurlProtocolServer("cal", services => new CalendarServer(services.GetStore<CalendarStore>())));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));
    }
}
