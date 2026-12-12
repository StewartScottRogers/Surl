using Surl.Core;
using Surl.Extended.Protocol.Grpc;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// The <c>grpc</c> store (ADR-0116 amendment 3) over a scripted-method book made directly, with no server started: scripted
/// through its generic operations, then reset, snapshotted and restored with the instance.
/// </summary>
[TestClass]
public sealed class GrpcScriptedMethodStoreOperationsTests
{
    private static readonly StoreName Grpc = new("grpc");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceHoldingTheGrpcStore_ListsAddMethodAndListMethodsWithTheirKinds()
    {
        await using var instance = Create();

        var grpc = instance.Stores.DescribeStores().Single(store => store.Store == Grpc);

        CollectionAssert.AreEqual(new[] { "add_method", "list_methods" }, grpc.Operations.Select(operation => operation.Name).ToArray());
        CollectionAssert.AreEqual(new[] { StoreOperationKind.Seed, StoreOperationKind.List }, grpc.Operations.Select(operation => operation.Kind).ToArray());
        CollectionAssert.AreEqual(
            new[] { "service", "method", "message_base64", "status_code", "status_message", "keep_on_reset" },
            grpc.Operations[0].Arguments.Select(argument => argument.Name).ToArray());
        Assert.AreEqual(StoreArgumentType.Text, grpc.Operations[0].Arguments.Single(argument => argument.Name == "message_base64").Type);
    }

    [TestMethod]
    public async Task RunOperationAsync_AddMethodWithAMessage_ScriptsTheDecodedBytesAndStatusOk()
    {
        var methods = new GrpcScriptedMethods();
        await using var instance = Create(methods);

        await AddAsync(instance, ("service", "greet.v1.Greeter"), ("method", "SayHello"), ("message_base64", "CgtIZWxsbywgQWRhLg=="));

        var method = methods.Methods.Single();
        CollectionAssert.AreEqual((byte[])[0x0A, 0x0B, .. "Hello, Ada."u8], method.Reply);
        Assert.AreEqual(GrpcStatus.Ok, method.Status);
    }

    [TestMethod]
    public async Task RunOperationAsync_AddMethodWithAStatus_ScriptsTheStatusAndNoMessage()
    {
        var methods = new GrpcScriptedMethods();
        await using var instance = Create(methods);

        await AddAsync(instance, ("service", "greet.v1.Greeter"), ("method", "SayHello"), ("status_code", 3L), ("status_message", "name is required"));

        var method = methods.Methods.Single();
        Assert.IsNull(method.Reply);
        Assert.AreEqual(new GrpcStatus(GrpcStatusCode.InvalidArgument, "name is required"), method.Status);
    }

    [TestMethod]
    public async Task RunOperationAsync_AStatusCodeBeyondTheIntegerRange_IsRefusedAsOutsideZeroToSixteen()
    {
        await using var instance = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("service", "a.B"), ("method", "M"), ("status_code", long.MaxValue)));

        StringAssert.Contains(refusal.Message, "0 to 16");
    }

    [TestMethod]
    public async Task RunOperationAsync_MessageBase64ThatDoesNotDecode_IsRefusedNamingTheArgumentNotItsValue()
    {
        await using var instance = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("service", "a.B"), ("method", "M"), ("message_base64", "not*base64!")));

        Assert.AreEqual("message_base64 is not valid base64.", refusal.Message);
    }

    [TestMethod]
    public async Task RunOperationAsync_MessageBase64LongerThanOneMebibyteDecodes_IsRefusedBeforeItIsDecoded()
    {
        var methods = new GrpcScriptedMethods();
        await using var instance = Create(methods);

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("service", "a.B"), ("method", "M"), ("message_base64", new string('A', 1_500_000))));

        StringAssert.Contains(refusal.Message, "more than the 1048576 bytes");
        Assert.IsEmpty(methods.Methods);
    }

    [TestMethod]
    public async Task RunOperationAsync_AMethodTheBookRefuses_IsTheStoresOwnRefusalInTheBooksText()
    {
        await using var instance = Create();

        var refusal = await Assert.ThrowsExactlyAsync<StoreOperationRefusedException>(
            () => AddAsync(instance, ("service", "a b"), ("method", "M")));

        StringAssert.Contains(refusal.Message, "The service must be");
    }

    [TestMethod]
    public async Task RunOperationAsync_ACancelledToken_ThrowsOperationCancelled()
    {
        await using var instance = Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => instance.Stores.RunOperationAsync(
            Grpc,
            "add_method",
            new Dictionary<string, StoreArgumentValue> { ["service"] = StoreArgumentValue.Text("a.B"), ["method"] = StoreArgumentValue.Text("M") },
            new TestStoreResultWriter(),
            cancelled.Token));
    }

    [TestMethod]
    public async Task RunOperationAsync_ListMethods_WritesEachMethodWithItsStatusAndMessageSize()
    {
        await using var instance = Create();
        await AddAsync(instance, ("service", "a.B"), ("method", "Ok"), ("message_base64", "AQID"));
        await AddAsync(instance, ("service", "a.B"), ("method", "Fail"), ("status_code", 5L), ("status_message", "gone"));

        var writer = new TestStoreResultWriter();
        await instance.Stores.RunOperationAsync(Grpc, "list_methods", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);

        CollectionAssert.AreEqual(
            new[]
            {
                "methods[", "service=a.B", "method=Ok", "status_code=0", "status_message=", "message_bytes=3",
                "service=a.B", "method=Fail", "status_code=5", "status_message=gone", "message_bytes=-1", "]",
            },
            writer.Written.ToArray());
    }

    [TestMethod]
    public async Task ResetSnapshotAndRestore_OfTheGrpcStore_DropKeepAndPutBackMethods()
    {
        var methods = new GrpcScriptedMethods();
        await using var instance = Create(methods);
        await AddAsync(instance, ("service", "a.B"), ("method", "Kept"), ("keep_on_reset", true));
        await AddAsync(instance, ("service", "a.B"), ("method", "Dropped"));
        var snapshot = await instance.Stores.TakeSnapshotAsync(Grpc, TestContext.CancellationToken);

        await instance.Stores.ResetAsync(Grpc, TestContext.CancellationToken);
        var afterReset = methods.Methods.Select(method => method.Method).ToArray();
        await instance.Stores.RestoreAsync(snapshot, TestContext.CancellationToken);
        var afterRestore = methods.Methods.Select(method => method.Method).ToArray();

        CollectionAssert.AreEqual(new[] { "Kept" }, afterReset);
        CollectionAssert.AreEqual(new[] { "Kept", "Dropped" }, afterRestore);
    }

    private static TestStoreInstance Create(GrpcScriptedMethods? methods = null) =>
        TestStoreInstance.Create(additionalStoresOverEvents: [events => GrpcScriptedMethodStoreRegistration.For(methods ?? new GrpcScriptedMethods(), events)]);

    private Task AddAsync(TestStoreInstance instance, params (string Name, object Value)[] given) =>
        instance.Stores.RunOperationAsync(
            Grpc,
            "add_method",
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
}
