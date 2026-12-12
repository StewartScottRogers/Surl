using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>grpc</c> store (ADR-0116 amendment 3): held only when <c>grpc</c> or <c>grpcs</c> is served, and seeded through its
/// generic operations from <c>--seed</c> before any listener binds.
/// </summary>
[TestClass]
public sealed class GrpcScriptedMethodStoreTests
{
    private static readonly StoreName Grpc = new("grpc");

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task DescribeStores_AnInstanceServingNoGrpc_HoldsNoGrpcStore()
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse(["pop3://127.0.0.1:0/"], ["pop3"]).CommandLine!,
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        await using var running = start.Serving!;

        Assert.IsFalse(running.Stores.DescribeStores().Any(store => store.Store == Grpc));
    }

    [TestMethod]
    public async Task ComposeAsync_SeedOption_ScriptsTheMethodBeforeAnyListenerBinds()
    {
        await using var running = await ComposeAsync(
            "--seed", "grpc:add_method;service=greet.v1.Greeter;method=SayHello;message_base64=CgtIZWxsbywgQWRhLg%3D%3D");

        var writer = new RecordingWriter();
        await running.Stores.RunOperationAsync(Grpc, "list_methods", new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        CollectionAssert.Contains(writer.Written, "method=SayHello");
        CollectionAssert.Contains(writer.Written, "message_bytes=13");
    }

    private async Task<ComposedServing> ComposeAsync(params string[] options)
    {
        var start = await SurlServerComposition.ComposeAsync(
            CommandLineParser.Parse([.. options, "--allow-anonymous", "grpc://127.0.0.1:0/"], ["grpc"]).CommandLine!,
            new StartTestSeams().Seams,
            TestContext.CancellationToken);
        Assert.IsNull(start.Failure);
        return start.Serving!;
    }

    private sealed class RecordingWriter : IStoreResultWriter
    {
        public List<string> Written { get; } = [];

        public void Text(string name, string? value) => Written.Add($"{name}={value}");

        public void Number(string name, long value) => Written.Add($"{name}={value}");

        public void Flag(string name, bool value) => Written.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Written.Add($"{name}={value.Length}");

        public void BeginList(string name) => Written.Add($"{name}[");

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList() => Written.Add("]");
    }
}
