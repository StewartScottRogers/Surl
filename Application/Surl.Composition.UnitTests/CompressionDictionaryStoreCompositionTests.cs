using System.Security.Cryptography;
using System.Text;
using Surl.Core;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The <c>compression_dictionaries</c> store reaching a composed HTTP server (ADR-0214 decision 8, BL-2893): held by an instance that
/// serves <c>http</c>, shared with the rules the server answers from, and kept across a reset only for the rules the options gave
/// or a seed asked to keep, over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private static readonly StoreName DictionaryStoreName = new("compression_dictionaries");

    [TestMethod]
    public async Task ComposeAsync_HttpInstance_HoldsTheCompressionDictionariesStoreWithItsFourOperations()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--allow-anonymous", "http://127.0.0.1:0/"), new StartTestSeams(new FakeListenerFactory()).Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;

        var store = serving.Stores.DescribeStores().Single(held => held.Store == DictionaryStoreName);

        CollectionAssert.AreEqual(
            new[] { "add_dictionary", "remove_dictionary", "list_dictionaries", "read_uses" }, store.Operations.Select(operation => operation.Name).ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_AnInstanceServingNoHttp_HoldsNoCompressionDictionariesStore()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--allow-anonymous", "ftp://127.0.0.1:0/"), new StartTestSeams(new FakeListenerFactory()).Seams, TestContext.CancellationToken);
        await using var serving = start.Serving!;

        Assert.IsFalse(serving.Stores.DescribeStores().Any(held => held.Store == DictionaryStoreName));
    }

    [TestMethod]
    public async Task ComposeAsync_ARuleAddedThroughTheStore_IsTheRuleTheServerAnswersWithAndReadUsesReportsTheDczAnswer()
    {
        var hash = Convert.ToBase64String(SHA256.HashData(DictionaryBytes));
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(DictionaryRequest("/pages/a.html", $":{hash}:")));
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--seed", "compression_dictionaries:add_dictionary;path=/dict/site.dict;match=/pages/*", "--allow-anonymous", "http://127.0.0.1:0/"),
            new StartTestSeams(new FakeListenerFactory
            {
                ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
            }).Seams with
            { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        await SeedDictionaryFileAsync(serving, "/dict/site.dict", DictionaryBytes);
        await SeedDictionaryFileAsync(serving, "/pages/a.html", [.. DictionaryBytes, .. "<p>and more</p>"u8.ToArray()]);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        var reply = Encoding.ASCII.GetString(connection.WrittenBytes);
        var uses = await RunDictionaryOperationAsync(serving, "read_uses");

        StringAssert.Contains(reply, "Content-Encoding: dcz");
        CollectionAssert.Contains(uses, "path=/pages/a.html");
        CollectionAssert.Contains(uses, "dictionary_path=/dict/site.dict");
        CollectionAssert.Contains(uses, "coding=dcz");
    }

    [TestMethod]
    public async Task ComposeAsync_AResetOfAnInstanceWithDictionaries_KeepsTheOptionsRuleAndDropsOneAddedWithoutKeepOnReset()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse(
                "--compression-dictionary", "/dict/site.dict",
                "--seed", "compression_dictionaries:add_dictionary;path=/dict/other.dict",
                "--seed", "compression_dictionaries:add_dictionary;path=/dict/kept.dict;keep_on_reset",
                "--allow-anonymous",
                "http://127.0.0.1:0/"),
            new StartTestSeams(new FakeListenerFactory()).Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        var before = await RunDictionaryOperationAsync(serving, "list_dictionaries");

        await serving.Stores.ResetAsync(TestContext.CancellationToken);
        var after = await RunDictionaryOperationAsync(serving, "list_dictionaries");

        CollectionAssert.AreEquivalent(
            new[] { "path=/dict/site.dict", "path=/dict/other.dict", "path=/dict/kept.dict" }, before.Where(line => line.StartsWith("path=", StringComparison.Ordinal)).ToArray());
        CollectionAssert.AreEquivalent(
            new[] { "path=/dict/site.dict", "path=/dict/kept.dict" }, after.Where(line => line.StartsWith("path=", StringComparison.Ordinal)).ToArray());
    }

    private async Task<List<string>> RunDictionaryOperationAsync(ComposedServing serving, string operation)
    {
        var writer = new RecordingDictionaryResultWriter();
        await serving.Stores.RunOperationAsync(
            DictionaryStoreName, operation, new Dictionary<string, StoreArgumentValue>(StringComparer.Ordinal), writer, TestContext.CancellationToken);

        return writer.Written;
    }

    private sealed class RecordingDictionaryResultWriter : IStoreResultWriter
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
