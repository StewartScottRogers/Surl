using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>routes</c> store (ADR-0201) over a scripted-response book made directly, with no server started (ADR-0206, BL-2574):
/// scripted through its generic operations, then reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class ScriptedResponseStoreOperationsTests
{
    private static readonly StoreName Routes = new("routes");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceHoldingRoutes_ListsTheThreeRouteOperationsWithTheirKinds()
    {
        await using var instance = Create();

        var routes = instance.Stores.DescribeStores().Single(store => store.Store == Routes);

        CollectionAssert.AreEqual(new[] { "add_route", "list_routes", "read_requests" }, routes.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(
            new[] { StoreOperationKind.Seed, StoreOperationKind.List, StoreOperationKind.Read },
            routes.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "method", "path", "status", "body", "body_base64", "content_type", "headers", "times", "keep_on_reset", "interim" },
            routes.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
        var bodyBase64 = routes.Operations[0].Arguments.Single(argument => argument.Name == "body_base64");
        Assert.AreEqual(StoreArgumentType.Text, bodyBase64.Type);
        Assert.IsFalse(bodyBase64.IsRequired);
    }

    [TestMethod]
    public async Task RunOperationAsync_BodyBase64_AnswersThoseBytesAsOctetStream()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        await AddAsync(instance, ("method", "POST"), ("path", "/x"), ("body_base64", "AAEC/w=="));

        var route = responses.Routes.Single().Route;
        CollectionAssert.AreEqual(new byte[] { 0, 1, 2, 255 }, route.Body);
        Assert.AreEqual("application/octet-stream", route.ContentType);
    }

    [TestMethod]
    public async Task RunOperationAsync_BodyBase64WithContentType_KeepsTheContentType()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        await AddAsync(instance, ("method", "POST"), ("path", "/x"), ("body_base64", "AAEC/w=="), ("content_type", "application/connect+proto"));

        Assert.AreEqual("application/connect+proto", responses.Routes.Single().Route.ContentType);
    }

    [TestMethod]
    public async Task RunOperationAsync_BodyBase64WithBody_IsRefusedNamingBothArguments()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("method", "GET"), ("path", "/x"), ("body", "secret-text"), ("body_base64", "AAEC/w==")));

        Assert.AreEqual("Give body or body_base64, not both.", refusal.Message);
        Assert.IsEmpty(responses.Routes);
    }

    [TestMethod]
    public async Task RunOperationAsync_BodyBase64ThatDoesNotDecode_IsRefusedNamingTheArgumentNotItsValue()
    {
        await using var instance = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("method", "GET"), ("path", "/x"), ("body_base64", "not*base64!")));

        Assert.AreEqual("body_base64 is not valid base64.", refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_BodyBase64DecodingPastOneMebibyte_IsRefusedAndTheLimitIsOnTheDecodedBytes()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("method", "GET"), ("path", "/x"), ("body_base64", Convert.ToBase64String(new byte[(1024 * 1024) + 1]))));
        await AddAsync(instance, ("method", "GET"), ("path", "/y"), ("body_base64", Convert.ToBase64String(new byte[1024 * 1024])));

        StringAssert.StartsWith(refusal.Message, "body_base64 decodes to more than");
        Assert.AreEqual(1024 * 1024, responses.Routes.Single().Route.Body.Length);
    }

    [TestMethod]
    public async Task RunOperationAsync_AddRouteThenList_WritesTheRouteAndPublishesSeeded()
    {
        await using var instance = Create();
        await using var subscription = instance.Events.Subscribe(new SurlEventSubscriptionOptions());

        await AddAsync(instance, ("method", "post"), ("path", "/orders/*"), ("status", 201L), ("times", 2L));
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(new[] { "routes[", "id=r1", "method=POST", "path=/orders/*", "status=201", "remaining=2", "]" }, writer.Written);
        Assert.IsTrue(subscription.TryRead(out var published));
        var changed = (StoreChangedEvent)published!;
        Assert.AreEqual((Routes, "r1"), (changed.Store, changed.Name));
        Assert.AreEqual(StoreChange.Seeded, changed.Change);
    }

    [TestMethod]
    public async Task RunOperationAsync_ARouteTheBookRefuses_IsTheStoresRefusalAndAddsNothing()
    {
        await using var instance = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("method", "GET"), ("path", "nope")));

        StringAssert.StartsWith(refusal.Message, "The path must start with /");
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        CollectionAssert.AreEqual(new[] { "routes[", "]" }, writer.Written);
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheRoutesStore_DropKeepAndPutBackRoutes()
    {
        await using var instance = Create();
        await AddAsync(instance, ("method", "GET"), ("path", "/kept"), ("keep_on_reset", true));
        await AddAsync(instance, ("method", "GET"), ("path", "/dropped"));
        var snapshot = await instance.Stores.TakeSnapshotAsync(Routes, TestContext.CancellationToken);

        await instance.Stores.ResetAsync(Routes, TestContext.CancellationToken);
        var afterReset = await ListPathsAsync(instance);
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = await ListPathsAsync(instance);

        CollectionAssert.AreEqual(new[] { "path=/kept" }, afterReset);
        CollectionAssert.AreEqual(new[] { "path=/kept", "path=/dropped" }, afterRestore);
    }

    [TestMethod]
    public async Task RunOperationAsync_OneInterimResponse_IsHeldAndTheRouteAnswersWithIt()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        await AddAsync(instance, ("method", "GET"), ("path", "/x"), ("interim", "103\nLink: </s.css>; rel=preload"));

        var interim = responses.Match("GET", "/x")!.InterimResponses!.Single();
        Assert.AreEqual(103, interim.Status.Code);
        Assert.AreEqual("Early Hints", interim.Status.ReasonPhrase);
        CollectionAssert.AreEqual(new[] { new KeyValuePair<string, string>("Link", "</s.css>; rel=preload") }, interim.Fields.ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_SeveralInterimResponsesWithCrLfAndABlankLine_AreHeldInOrder()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        await AddAsync(instance, ("method", "GET"), ("path", "/x"), ("interim", "\r\n100\r\n\r\n102\r\n\r\n\r\n104\r\nUpload-Draft-Interop-Version:6\r\n\r\n150\r\n"));

        var held = responses.Match("GET", "/x")!.InterimResponses!;
        CollectionAssert.AreEqual(new[] { 100, 102, 104, 150 }, held.Select(response => response.Status.Code).ToArray());
        CollectionAssert.AreEqual(new[] { "Continue", "Processing", "Upload Resumption Supported", "Interim" }, held.Select(response => response.Status.ReasonPhrase).ToArray());
        CollectionAssert.AreEqual(new[] { new KeyValuePair<string, string>("Upload-Draft-Interop-Version", "6") }, held[2].Fields.ToArray());
    }

    [TestMethod]
    public async Task RunOperationAsync_InterimWithABase64Body_IsHeldToo()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        await AddAsync(instance, ("method", "GET"), ("path", "/x"), ("body_base64", "AAEC/w=="), ("interim", "103"));

        Assert.AreEqual(103, responses.Match("GET", "/x")!.InterimResponses!.Single().Status.Code);
    }

    [TestMethod]
    public async Task RunOperationAsync_AnEmptyInterimOrNone_LeavesTheRouteWithoutInterimResponses()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);

        await AddAsync(instance, ("method", "GET"), ("path", "/empty"), ("interim", string.Empty));
        await AddAsync(instance, ("method", "GET"), ("path", "/none"));

        Assert.IsNull(responses.Match("GET", "/empty")!.InterimResponses);
        Assert.IsNull(responses.Match("GET", "/none")!.InterimResponses);
    }

    [TestMethod]
    public async Task RunOperationAsync_InterimTheStoreRefuses_NamesTheArgumentAndNeverEchoesAValue()
    {
        await using var instance = Create();
        var secret = "SECRET-VALUE";
        var tooManyFields = "103\n" + string.Join('\n', Enumerable.Range(0, ScriptedHttpResponses.MaxInterimFields + 1).Select(_ => "X: " + secret));
        (string Interim, string Cause)[] cases =
        [
            ("101\nX: " + secret, "outside 100 to 199 or is 101"),
            ("200\nX: " + secret, "outside 100 to 199 or is 101"),
            ("10\nX: " + secret, "three-digit status"),
            ("1033\nX: " + secret, "three-digit status"),
            ("abc", "three-digit status"),
            ("103\nno colon " + secret, "not Name: value"),
            ("103\n: " + secret, "not Name: value"),
            ("103\nContent-Length: " + secret, "Content-Length"),
            ("103\nTransfer-Encoding: " + secret, "Transfer-Encoding"),
            ("103\nBad Name: " + secret, "bad name"),
            (tooManyFields, "more than the 16"),
            (string.Join("\n\n", Enumerable.Repeat("103\nX: " + secret, ScriptedHttpResponses.MaxInterimResponses + 1)), "more than the 8"),
            ("103\nX: " + new string('a', ScriptedHttpResponses.MaxInterimCharacters), "characters, more than the 8192"),
        ];

        foreach (var (interim, cause) in cases)
        {
            var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
                () => AddAsync(instance, ("method", "GET"), ("path", "/x"), ("interim", interim)));

            StringAssert.Contains(refusal.Message, cause);
            StringAssert.Contains(refusal.Message, "(Parameter 'interim')");
            Assert.DoesNotContain(secret, refusal.Message, StringComparison.Ordinal);
        }

        Assert.IsEmpty(await ListPathsAsync(instance));
    }

    [TestMethod]
    public async Task RunOperationAsync_InterimRoute_IsListedAsTheArgumentTextAndCanBeAddedAgain()
    {
        var responses = new ScriptedHttpResponses();
        await using var instance = Create(responses);
        await AddAsync(instance, ("method", "GET"), ("path", "/x"), ("interim", "103\r\nLink:   </a>  \r\n\r\n\r\n104\r\nUpload-Draft-Interop-Version: 6\r\n"));

        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);

        var listed = writer.Written.Single(line => line.StartsWith("interim=", StringComparison.Ordinal))["interim=".Length..];
        Assert.AreEqual("103\nLink: </a>\n\n104\nUpload-Draft-Interop-Version: 6", listed);
        await AddAsync(instance, ("method", "GET"), ("path", "/again"), ("interim", listed));
        CollectionAssert.AreEqual(
            responses.Match("GET", "/x")!.InterimResponses!.Select(response => (response.Status.Code, string.Join('|', response.Fields.Select(field => field.Key + field.Value)))).ToArray(),
            responses.Match("GET", "/again")!.InterimResponses!.Select(response => (response.Status.Code, string.Join('|', response.Fields.Select(field => field.Key + field.Value)))).ToArray());
    }

    private static TestStoreInstance Create(ScriptedHttpResponses? responses = null) =>
        TestStoreInstance.Create(additionalStoresOverEvents: [events => ScriptedResponseStoreRegistration.For(responses ?? new ScriptedHttpResponses(), events)]);

    private Task AddAsync(TestStoreInstance instance, params (string Name, object Value)[] given) =>
        instance.Stores.RunOperationAsync(
            Routes,
            "add_route",
            given.ToDictionary(
                pair => pair.Name,
                pair => pair.Value switch
                {
                    string text => StoreArgumentValue.Text(text),
                    long number => StoreArgumentValue.Integer(number),
                    _ => StoreArgumentValue.Flag((bool)pair.Value),
                },
                StringComparer.Ordinal),
            new TestStoreResultWriter(),
            TestContext.CancellationToken);

    private async Task<string[]> ListPathsAsync(TestStoreInstance instance)
    {
        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Routes, "list_routes", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return [.. writer.Written.Where(line => line.StartsWith("path=", StringComparison.Ordinal))];
    }
}
