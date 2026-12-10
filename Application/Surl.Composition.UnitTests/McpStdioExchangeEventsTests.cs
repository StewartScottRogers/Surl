using System.Text;
using Surl.Cli;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

[TestClass]
public sealed class McpStdioExchangeEventsTests
{
    private const string InitializeLine =
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test\",\"version\":\"1\"}}}\n";

    private const string WriteFileLine =
        "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"write_file\",\"arguments\":{\"path\":\"up.txt\",\"text\":\"sent\"}}}\n";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ServeAsync_OnAnEventStream_PublishesTheSessionAsOneExchangeLikeAConnection()
    {
        var events = new SurlEventStream(TimeProvider.System);
        await using var subscription = events.Subscribe(new SurlEventSubscriptionOptions { IncludeBytes = true });
        var inputText = InitializeLine + WriteFileLine;
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(inputText));
        using var output = new MemoryStream();

        await McpStdioComposition.ServeAsync(
            CommandLineParser.Parse(["mcp+stdio:", "--allow-uploads"], ["mcp+stdio"]).CommandLine!,
            TimeProvider.System,
            input,
            output,
            TextWriter.Null,
            TestContext.CancellationToken,
            events);

        var published = new List<SurlEvent>();
        while (subscription.TryRead(out var next))
        {
            published.Add(next!);
        }

        var started = (ExchangeStartedEvent)published[0];
        Assert.AreEqual("mcp+stdio:", started.ListenUrl);
        Assert.AreEqual("mcp+stdio", started.Scheme);
        Assert.AreEqual("standard streams", started.Client.ToString());
        Assert.AreEqual(System.Net.Sockets.AddressFamily.Unspecified, started.Client.AddressFamily);
        var received = published.OfType<ExchangeBytesEvent>().Where(e => e.Direction == ExchangeDirection.Received);
        Assert.AreEqual(inputText, Encoding.UTF8.GetString([.. received.SelectMany(e => e.Bytes.ToArray())]));
        var sent = published.OfType<ExchangeBytesEvent>().Where(e => e.Direction == ExchangeDirection.Sent);
        Assert.AreEqual(Encoding.UTF8.GetString(output.ToArray()), Encoding.UTF8.GetString([.. sent.SelectMany(e => e.Bytes.ToArray())]));
        var change = published.OfType<StoreChangedEvent>().Single();
        Assert.AreEqual(started.ExchangeId, change.ExchangeId);
        Assert.AreEqual(StoreName.Content, change.Store);
        var ended = (ExchangeEndedEvent)published[^1];
        Assert.AreEqual(started.ExchangeId, ended.ExchangeId);
        Assert.AreEqual(inputText.Length, ended.ReceivedByteCount);
        Assert.AreEqual(output.Length, ended.SentByteCount);
    }

    [TestMethod]
    public async Task ExchangeLoggingStream_ReadsAndWritesAreLogged_AndTheOtherMembersAreNotSupported()
    {
        var log = new RecordingExchangeLog();
        using var input = new MemoryStream([1, 2, 3]);
        using var output = new MemoryStream();
        await using var stream = new ExchangeLoggingStream(input, output, log);
        var buffer = new byte[8];

        var count = await stream.ReadAsync(buffer.AsMemory(), TestContext.CancellationToken);
        await stream.WriteAsync(new byte[] { 9 }, TestContext.CancellationToken);
        await stream.FlushAsync(TestContext.CancellationToken);

        Assert.AreEqual(3, count);
        CollectionAssert.AreEqual(new byte[] { 9 }, output.ToArray());
        Assert.IsTrue(stream.CanRead && stream.CanWrite && !stream.CanSeek);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Flush());
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Read(buffer, 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(buffer, 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(0));
    }
}
