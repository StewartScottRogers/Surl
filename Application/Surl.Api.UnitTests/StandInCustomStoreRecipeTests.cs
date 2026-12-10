using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// Recipe (BL-2494, ADR-0200): one <see cref="SurlServer"/> runs SMTP and a test's own <c>cal</c> line protocol over
/// a test's own <c>calendar</c> store. The client side is the test's own socket code, the stand-in for another
/// person's test; no curl speaks <c>cal</c>. Loopback only, so these are fast tests.
/// </summary>
[TestClass]
public sealed class StandInCustomStoreRecipeTests
{
    private const string ControlToken = "0123456789abcdef0123456789abcdef";
    private const string MailText = "Subject: seeded\r\n\r\nseeded for alice\r\n";
    private static readonly StoreName Calendar = new("calendar");

    private readonly List<string> temporaryDirectories = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void DeleteTemporaryDirectories()
    {
        foreach (var directory in temporaryDirectories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task RunStoreOperationAsync_AddEventThroughTheGenericMemberAndTheControlRoute_BothLandInTheCalendar()
    {
        await using var server = await StartAsync();

        await SeedBothEventsAsync(server);

        var listed = await server.RunStoreOperationAsync(Calendar, "list_events", null, TestContext.CancellationToken);
        var titles = listed.Json.GetProperty("events").EnumerateArray().Select(item => item.GetProperty("title").GetString()).ToArray();
        CollectionAssert.AreEqual(new[] { "standup", "retro" }, titles);
        var mail = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, TestContext.CancellationToken);
        Assert.HasCount(1, mail.Messages);
    }

    [TestMethod]
    public async Task ACalClientListing_AfterBothSeeds_ReadsBothEvents()
    {
        await using var server = await StartAsync();
        await SeedBothEventsAsync(server);

        var answer = await ListThroughCalAsync(server);

        Assert.AreEqual("standup\r\nretro\r\nEND\r\n", answer);
    }

    [TestMethod]
    public async Task FindEvents_ChangeEventAdded_FindsTheTwoEventsAndNothingOfMail()
    {
        await using var server = await StartAsync();
        await SeedBothEventsAsync(server);

        var found = server.FindEvents(new SurlEventQuery { StoreName = Calendar, Change = new StoreChangeName("event_added") });

        var names = found.OfType<StoreChangedEvent>().Select(change => change.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "standup", "retro" }, names);
    }

    [TestMethod]
    public async Task SnapshotResetAndRestore_MailAndCalendarTogether_BringBothBack()
    {
        await using var server = await StartAsync();
        await SeedBothEventsAsync(server);
        var token = TestContext.CancellationToken;
        StoreName[] both = [StoreName.Mail, Calendar];

        var snapshot = await server.SnapshotAsync(both, token);
        await server.ResetAsync(both, token);
        var emptiedAnswer = await ListThroughCalAsync(server);
        var emptiedMail = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, token);
        await server.RestoreAsync(snapshot, both, token);
        var restoredAnswer = await ListThroughCalAsync(server);
        var restoredMail = await server.Mail.ListMessagesAsync("alice", "INBOX", 0, 100, token);

        Assert.AreEqual("END\r\n", emptiedAnswer);
        Assert.IsEmpty(emptiedMail.Messages);
        Assert.AreEqual("standup\r\nretro\r\nEND\r\n", restoredAnswer);
        Assert.HasCount(1, restoredMail.Messages);
    }

    [TestMethod]
    public async Task TwoInstancesSideBySide_EachHasItsOwnCalendar()
    {
        await using var first = await StartAsync();
        await using var second = await StartAsync();

        await first.RunStoreOperationAsync(Calendar, "add_event", Title("only-first"), TestContext.CancellationToken);

        Assert.AreEqual("only-first\r\nEND\r\n", await ListThroughCalAsync(first));
        Assert.AreEqual("END\r\n", await ListThroughCalAsync(second));
    }

    private static Dictionary<string, StoreArgumentValue> Title(string title) =>
        new(StringComparer.Ordinal) { ["title"] = StoreArgumentValue.Text(title) };

    private async Task<SurlServer> StartAsync()
    {
        var directory = Directory.CreateTempSubdirectory("surl-recipe-calendar-").FullName;
        temporaryDirectories.Add(directory);
        var tokenFile = Path.Combine(directory, "token.txt");
        await File.WriteAllTextAsync(tokenFile, ControlToken + "\n", TestContext.CancellationToken);
        var options = new SurlServerOptions { ControlListenUrl = "http://127.0.0.1:0", ControlTokenFile = tokenFile, RecordExchanges = true };
        options.ListenUrls.Add("smtp://127.0.0.1:0");
        options.ListenUrls.Add("cal://127.0.0.1:0");
        options.Accounts.Add(new SurlAccount("alice", "secret"));
        options.Stores.Add(new SurlStoreRegistration(Calendar, services => new CalendarStore(Calendar, StoreName.Accounts) { Events = services.Events }));
        options.ProtocolServers.Add(new SurlProtocolServer("cal", services => new CalendarProtocolServer(services.GetStore<CalendarStore>())));
        return await SurlServer.StartAsync(options, TestContext.CancellationToken);
    }

    private async Task SeedBothEventsAsync(SurlServer server)
    {
        var token = TestContext.CancellationToken;
        await server.RunStoreOperationAsync(Calendar, "add_event", Title("standup"), token);
        using var client = new HttpClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ControlToken);
        using var body = new StringContent("""{"arguments":{"title":"retro"}}""", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(new Uri(server.ControlUrl!, "v1/stores/calendar/operations/add_event"), body, token);
        var answer = await response.Content.ReadAsStringAsync(token);
        Assert.IsTrue(response.IsSuccessStatusCode, answer);
        Assert.AreEqual("add_event", JsonDocument.Parse(answer).RootElement.GetProperty("operation").GetString());
        await server.Mail.DeliverAsync("alice@x", Encoding.ASCII.GetBytes(MailText), token);
    }

    private async Task<string> ListThroughCalAsync(SurlServer server)
    {
        var url = server.BoundUrls.Single(bound => bound.Scheme == "cal");
        using var client = new TcpClient();
        await client.ConnectAsync(url.Host, url.Port, TestContext.CancellationToken);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes("LIST\r\n"), TestContext.CancellationToken);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync(TestContext.CancellationToken);
    }
}
