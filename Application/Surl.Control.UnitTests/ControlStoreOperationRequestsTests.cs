using Surl.Protocol.Abstractions;
using static Surl.Control.ControlHarness;

namespace Surl.Control;

/// <summary>The generic store routes (ADR-0200 decision 5, BL-2485).</summary>
[TestClass]
public sealed class ControlStoreOperationRequestsTests
{
    private const string Json = "application/json";

    public TestContext TestContext { get; set; } = null!;

    private static FakeControlTarget TargetWithCalendar()
    {
        var target = new FakeControlTarget();
        target.Described.Add(new ControlStoreDescription(
            new StoreName("calendar"),
            [
                new StoreOperation(
                    "add_event",
                    StoreOperationKind.Seed,
                    "Adds an event.",
                    [
                        new StoreArgument("title", StoreArgumentType.Text, true, "The title."),
                        new StoreArgument("minutes", StoreArgumentType.Integer, false, "Length."),
                        new StoreArgument("all_day", StoreArgumentType.Flag, false, "All day."),
                        new StoreArgument("note", StoreArgumentType.Bytes, false, "A note."),
                    ],
                    (_, _, _) => Task.CompletedTask),
                new StoreOperation("read_first", StoreOperationKind.Read, "Reads one.", [], (_, _, _) => Task.CompletedTask),
                new StoreOperation("list_events", StoreOperationKind.List, "Lists.", [], (_, _, _) => Task.CompletedTask),
            ]));

        return target;
    }

    // The error body writes an apostrophe as a JSON escape, as every control error body does.
    private static string Escaped(string message) => message.Replace("'", "\\u0027", StringComparison.Ordinal);

    private async Task<string> SendAsync(FakeControlTarget target, string method, string path, string? contentType = null, string? body = null) =>
        await ServeAsync(Endpoint(target), Request(method, path, contentType, body), new ManualTimeProvider(), TestContext.CancellationToken);

    [TestMethod]
    public async Task ListStores_EveryStoreAndOperationTheTargetDescribes_AreAnsweredInAdr0200Json()
    {
        var response = await SendAsync(TargetWithCalendar(), "GET", "/v1/stores");

        Assert.AreEqual("HTTP/1.1 200 OK", StatusLine(response));
        Assert.AreEqual(
            "{\"stores\":[{\"store\":\"calendar\",\"operations\":["
            + "{\"name\":\"add_event\",\"kind\":\"seed\",\"description\":\"Adds an event.\",\"arguments\":["
            + "{\"name\":\"title\",\"type\":\"text\",\"required\":true,\"description\":\"The title.\"},"
            + "{\"name\":\"minutes\",\"type\":\"integer\",\"required\":false,\"description\":\"Length.\"},"
            + "{\"name\":\"all_day\",\"type\":\"flag\",\"required\":false,\"description\":\"All day.\"},"
            + "{\"name\":\"note\",\"type\":\"bytes\",\"required\":false,\"description\":\"A note.\"}]},"
            + "{\"name\":\"read_first\",\"kind\":\"read\",\"description\":\"Reads one.\",\"arguments\":[]},"
            + "{\"name\":\"list_events\",\"kind\":\"list\",\"description\":\"Lists.\",\"arguments\":[]}]}]}",
            Body(response));
    }

    [TestMethod]
    public async Task ListStores_ATargetDescribingNothing_AnswersAnEmptyList()
    {
        var response = await SendAsync(new FakeControlTarget(), "GET", "/v1/stores");

        Assert.AreEqual("{\"stores\":[]}", Body(response));
    }

    [TestMethod]
    public async Task RunOperation_ASeedWithEveryArgumentType_PassesTheTypedArgumentsAndWritesTheResult()
    {
        var target = TargetWithCalendar();
        target.StoreResult = writer => writer.Text("id", "e1");
        var body = "{\"arguments\":{\"title\":\"lunch\",\"minutes\":30,\"all_day\":false,\"note\":\"aGk=\"}}";

        var response = await SendAsync(target, "POST", "/v1/stores/calendar/operations/add_event", Json, body);

        Assert.AreEqual("HTTP/1.1 200 OK", StatusLine(response));
        Assert.AreEqual("{\"store\":\"calendar\",\"operation\":\"add_event\",\"kind\":\"seed\",\"result\":{\"id\":\"e1\"}}", Body(response));
        CollectionAssert.AreEqual(new[] { "RunStoreOperation calendar add_event all_day=false,minutes=30,note=aGk=,title=lunch" }, target.Calls);
    }

    [TestMethod]
    public async Task RunOperation_AFlagGivenTrue_IsPassedAsTrue()
    {
        var target = TargetWithCalendar();

        var response = await SendAsync(target, "POST", "/v1/stores/calendar/operations/add_event", Json, "{\"arguments\":{\"title\":\"x\",\"all_day\":true}}");

        Assert.AreEqual("HTTP/1.1 200 OK", StatusLine(response));
        CollectionAssert.AreEqual(new[] { "RunStoreOperation calendar add_event all_day=true,title=x" }, target.Calls);
    }

    [TestMethod]
    public async Task RunOperation_AReadAndAListWithoutABody_WriteTheirResultsWithBytesAsBase64()
    {
        var target = TargetWithCalendar();
        target.StoreResult = writer =>
        {
            writer.Bytes("data", new byte[] { 104, 105 });
            writer.Number("count", 2);
            writer.Flag("more", true);
            writer.BeginList("items");
            writer.BeginItem();
            writer.Text("name", null);
            writer.EndItem();
            writer.EndList();
        };

        var read = await SendAsync(target, "POST", "/v1/stores/calendar/operations/read_first");
        var list = await SendAsync(target, "POST", "/v1/stores/calendar/operations/list_events", Json, "{}");

        Assert.AreEqual("{\"store\":\"calendar\",\"operation\":\"read_first\",\"kind\":\"read\",\"result\":{\"data\":\"aGk=\",\"count\":2,\"more\":true,\"items\":[{\"name\":null}]}}", Body(read));
        StringAssert.Contains(Body(list), "\"kind\":\"list\"");
        CollectionAssert.AreEqual(new[] { "RunStoreOperation calendar read_first ", "RunStoreOperation calendar list_events " }, target.Calls);
    }

    [TestMethod]
    [DataRow("/v1/stores/nope/operations/add_event", "no store named 'nope' has operations")]
    [DataRow("/v1/stores/Not-A-Name/operations/add_event", "no store named 'Not-A-Name' has operations")]
    [DataRow("/v1/stores/calendar/operations/nope", "the store 'calendar' has no operation 'nope'")]
    public async Task RunOperation_AnUnknownStoreOrOperationOrAnInvalidName_Is404AndNothingIsDone(string path, string message)
    {
        var target = TargetWithCalendar();

        var response = await SendAsync(target, "POST", path, Json, "{\"arguments\":{\"title\":\"x\"}}");

        Assert.AreEqual("HTTP/1.1 404 Not Found", StatusLine(response));
        Assert.AreEqual($"{{\"error\":\"not_found\",\"message\":\"{Escaped(message)}\"}}", Body(response));
        Assert.IsEmpty(target.Calls);
    }

    [TestMethod]
    [DataRow("{\"arguments\":{}}", "missing required argument 'title'")]
    [DataRow("{\"arguments\":{\"title\":\"x\",\"other\":1}}", "unknown argument 'other'")]
    [DataRow("{\"arguments\":{\"title\":1}}", "argument 'title' must be a string")]
    [DataRow("{\"arguments\":{\"title\":\"x\",\"minutes\":1.5}}", "argument 'minutes' must be a whole number")]
    [DataRow("{\"arguments\":{\"title\":\"x\",\"all_day\":\"yes\"}}", "argument 'all_day' must be true or false")]
    [DataRow("{\"arguments\":{\"title\":\"x\",\"note\":\"***\"}}", "argument 'note' must be a base64 string")]
    [DataRow("{\"arguments\":[]}", "the body must be a JSON object holding only an arguments object")]
    [DataRow("{\"other\":{}}", "the body must be a JSON object holding only an arguments object")]
    [DataRow("[1]", "the body must be a JSON object holding only an arguments object")]
    [DataRow("{not json", "the body must be a JSON object holding only an arguments object")]
    public async Task RunOperation_ABadArgumentOrBody_Is400AndNothingIsDone(string body, string message)
    {
        var target = TargetWithCalendar();

        var response = await SendAsync(target, "POST", "/v1/stores/calendar/operations/add_event", Json, body);

        Assert.AreEqual("HTTP/1.1 400 Bad Request", StatusLine(response));
        Assert.AreEqual($"{{\"error\":\"bad_request\",\"message\":\"{Escaped(message)}\"}}", Body(response));
        Assert.IsEmpty(target.Calls);
    }

    [TestMethod]
    public async Task RunOperation_ABodyOfAnotherMediaType_Is415()
    {
        var response = await SendAsync(TargetWithCalendar(), "POST", "/v1/stores/calendar/operations/add_event", "text/plain", "{}");

        Assert.AreEqual("HTTP/1.1 415 Unsupported Media Type", StatusLine(response));
    }

    [TestMethod]
    public async Task RunOperation_AStoresOwnRefusal_Is409Conflict()
    {
        var target = TargetWithCalendar();
        target.Failure = new ControlRefusalException(ControlRefusalKind.Conflict, "the calendar is full");

        var response = await SendAsync(target, "POST", "/v1/stores/calendar/operations/read_first");

        Assert.AreEqual("HTTP/1.1 409 Conflict", StatusLine(response));
        Assert.AreEqual("{\"error\":\"conflict\",\"message\":\"the calendar is full\"}", Body(response));
    }

    [TestMethod]
    public async Task RunStoreOperation_ATargetWrittenBeforeTheStoreRoutes_DescribesNoneAndRefusesNotFound()
    {
        IControlTarget target = new TargetWrittenBeforeDeliveredToControlTarget(new FakeControlTarget());

        Assert.IsEmpty(target.DescribeStores());
        var refusal = await Assert.ThrowsExactlyAsync<ControlRefusalException>(
            () => target.RunStoreOperationAsync(new StoreName("calendar"), "x", new Dictionary<string, StoreArgumentValue>(), new JsonStoreResultWriter(new System.Text.Json.Utf8JsonWriter(new MemoryStream())), TestContext.CancellationToken));

        Assert.AreEqual(ControlRefusalKind.NotFound, refusal.Kind);
    }

    [TestMethod]
    public void Routes_NoRouteOfTheSameMethodMatchesAnotherRoutesPath_SoTheStoreRoutesCollideWithNone()
    {
        var routes = Endpoint(new FakeControlTarget()).Routes(new ControlAnswers(TimeProvider.System), TimeProvider.System);

        foreach (var route in routes)
        {
            var sample = route.Template.Select(segment => segment switch { "{}" => "x", "{*}" => "x/y", _ => segment }).ToArray();
            var matching = routes.Where(other => other.Method == route.Method && other.Match(sample) is not null).ToArray();

            Assert.HasCount(1, matching, $"{route.Method} /v1/{string.Join('/', sample)}");
            Assert.AreSame(route, matching[0]);
        }

        Assert.IsTrue(routes.Any(route => route.Method == "GET" && route.Template.SequenceEqual(["stores"])));
        Assert.IsTrue(routes.Any(route => route.Method == "POST" && route.Template.SequenceEqual(["stores", "{}", "operations", "{}"])));
    }
}
