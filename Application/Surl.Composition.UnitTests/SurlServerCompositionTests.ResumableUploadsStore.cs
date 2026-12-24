using System.Text;
using Surl.Cli;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>uploads</c> store with <c>--resumable-uploads</c> on an instance that also composes the extended object servers,
/// as <c>surl</c> does by default, so their entries of the same name join the resumable one (ADR-0167 decision 3,
/// ADR-0221 decision 8, BL-2987). Over <see cref="FakeListenerFactory"/> with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static readonly string[] ResumableSeedOptions =
    [
        "--seed", "uploads:seed_upload;path=/resumed.bin;length=11;bytes=hello",
        "--seed", "uploads:seed_upload;path=/reset.bin;length=9;bytes=half",
        "--allow-uploads", "--allow-anonymous", "--resumable-uploads",
    ];

    [TestMethod]
    public async Task ComposeAsync_ResumableUploadsBesideTheObjectServers_ListsResumesAndResetsASeededUpload()
    {
        var factory = new FakeListenerFactory();
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. ResumableSeedOptions, ServedHttpUrl]), ExtendedInMemorySeams(factory), TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        await using var running = await ServeControlledAsync(serving, TextWriter.Null);
        var listed = await RunUploadsOperationAsync(serving, "list_uploads");
        var url = listed.Written.First(written => written.StartsWith("url=", StringComparison.Ordinal))["url=".Length..];

        var patched = await SendAsync(
            factory,
            ServedHttpUrl,
            $"PATCH {url} HTTP/1.1\r\nHost: x\r\nConnection: close\r\nTus-Resumable: 1.0.0\r\nUpload-Offset: 5\r\n"
            + "Content-Type: application/offset+octet-stream\r\nContent-Length: 6\r\n\r\n world");
        var resumed = await serving.Stores.ReadFileAsync("/resumed.bin", TestContext.CancellationToken);
        var stillListed = await RunUploadsOperationAsync(serving, "list_uploads");
        await serving.Stores.ResetAsync(TestContext.CancellationToken);
        var afterReset = await RunUploadsOperationAsync(serving, "list_uploads");

        CollectionAssert.Contains(listed.Written.ToList(), "path=/resumed.bin");
        CollectionAssert.Contains(listed.Written.ToList(), "path=/reset.bin");
        StringAssert.StartsWith(patched, "HTTP/1.1 204");
        Assert.AreEqual("hello world", Encoding.ASCII.GetString(resumed.Value!.Bytes.Span));
        CollectionAssert.Contains(stillListed.Written.ToList(), "path=/reset.bin");
        CollectionAssert.DoesNotContain(afterReset.Written.ToList(), "path=/reset.bin");
    }

    [TestMethod]
    public async Task ServeAsync_ControlWithResumableUploadsBesideTheObjectServers_ListsAndSeedsTheUploadsStore()
    {
        var factory = new FakeListenerFactory();
        var seams = ExtendedInMemorySeams(factory) with { ReadStartFile = _ => Encoding.ASCII.GetBytes(GoodToken + "\n") };
        var start = await SurlServerComposition.ComposeAsync(
            ControlCommandLine("--allow-uploads", "--resumable-uploads"), seams, TestContext.CancellationToken);
        Assert.IsNull(start.Failure, start.Failure?.Lines[0]);
        await using var serving = start.Serving!;
        await using var running = await ServeControlledAsync(serving, TextWriter.Null);
        const string Body = "{\"arguments\":{\"path\":\"/a.bin\",\"length\":10}}";

        var stores = await SendAsync(factory, ControlUrl, ControlRequest("GET", "/v1/stores"));
        var seeded = await SendAsync(
            factory,
            ControlUrl,
            $"POST /v1/stores/uploads/operations/seed_upload HTTP/1.1\r\nHost: x\r\nConnection: close\r\nAuthorization: Bearer {GoodToken}\r\n"
            + $"Content-Type: application/json\r\nContent-Length: {Body.Length}\r\n\r\n{Body}");

        StringAssert.Contains(stores, "\"store\":\"uploads\"");
        StringAssert.Contains(stores, "\"name\":\"seed_upload\"");
        StringAssert.StartsWith(seeded, "HTTP/1.1 200");
        StringAssert.Contains(seeded, "/.surl-uploads/");
    }

    private static SurlServerCompositionSeams ExtendedInMemorySeams(FakeListenerFactory factory) =>
        new StartTestSeams(factory).Seams with
        {
            AreExtensionsTurnedOn = true,
            ContentWithoutDataDirectory = new InMemoryContentFileSystem(TimeProvider.System),
        };

    private async Task<UploadTextRecorder> RunUploadsOperationAsync(ComposedServing serving, string operation)
    {
        var writer = new UploadTextRecorder();
        await serving.Stores.RunOperationAsync(
            StoreKind.Uploads, operation, new Dictionary<string, StoreArgumentValue>(), writer, TestContext.CancellationToken);
        return writer;
    }

    private sealed class UploadTextRecorder : IStoreResultWriter
    {
        public List<string> Written { get; } = [];

        public void Text(string name, string? value) => Written.Add($"{name}={value}");

        public void Number(string name, long value) => Written.Add($"{name}={value}");

        public void Flag(string name, bool value) => Written.Add($"{name}={value}");

        public void Bytes(string name, ReadOnlyMemory<byte> value) => Written.Add($"{name}={value.Length}");

        public void BeginList(string name)
        {
        }

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }
    }
}
