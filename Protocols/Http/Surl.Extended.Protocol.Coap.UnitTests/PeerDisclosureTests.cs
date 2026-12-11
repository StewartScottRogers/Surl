using System.Text;
using Surl.Content;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Coap;

/// <summary>
/// What a CoAP client may learn (NFR-019, ADR-0207 layer 2): behind a refused login, a file that is not there, a
/// content store that fails with a planted path, user name and message, a malformed message and a message past
/// the limit, no datagram the server sends holds a planted value.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const string FailureText =
        $"{PlantedPeerSecrets.ExceptionMessage} {PlantedPeerSecrets.WindowsPath} {PlantedPeerSecrets.PosixPath} {PlantedPeerSecrets.UserName} {PlantedPeerSecrets.VersionString}";

    private static readonly TimeSpan PatienceLimit = TimeSpan.FromSeconds(10);

    private static readonly CoapAccessRules Anonymous = new(AllowsAnonymous: true, IsLoginRequiredToRead: () => false);

    // A CON GET for the single path segment, Message ID 1 and token 0xC0 as RFC 7252 section 3 lays them out.
    private static byte[] Get(string segment) => [0x41, 0x01, 0x00, 0x01, 0xC0, (byte)(0xB0 | segment.Length), .. Encoding.ASCII.GetBytes(segment)];

    private static void AssertNothingPlanted(IReadOnlyList<byte[]> sent)
    {
        Assert.IsNotEmpty(sent, "The server sent nothing.");
        Assert.IsFalse(sent.Any(datagram => PlantedPeerSecrets.ContainsAny(datagram)), "A planted value reached the client.");
    }

    [TestMethod]
    public async Task ServeAsync_GetWithNoLoginWhereOneIsRequired_SendsNoPlantedValue()
    {
        var server = new CoapProtocolServer(new CoapTestStore().Store, new CoapAccessRules(AllowsAnonymous: false, () => true), new UnitTestCoapRandomSource());

        var sent = await ServeAsync(server, ExchangeLimits.Default, Get("f.txt"));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task ServeAsync_GetOfAFileThatIsNotThere_SendsNoPlantedValue()
    {
        var server = new CoapProtocolServer(new CoapTestStore().Store, Anonymous, new UnitTestCoapRandomSource());

        var sent = await ServeAsync(server, ExchangeLimits.Default, Get("missing"));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    [DataRow(typeof(IOException))]
    [DataRow(typeof(UnauthorizedAccessException))]
    public async Task ServeAsync_StoreFailingWithPlantedPathUserAndMessage_SendsNoPlantedValue(Type failureType)
    {
        var failure = (Exception)Activator.CreateInstance(failureType, FailureText)!;
        var root = InMemoryContentFileSystem.RootPath;
        var store = new ContentStore(root, new UnitTestThrowingContentFileSystem(root, failure), new ContentExposureOptions());
        var server = new CoapProtocolServer(store, Anonymous, new UnitTestCoapRandomSource());

        var sent = await ServeAsync(server, ExchangeLimits.Default, Get("f.txt"));

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task ServeAsync_StoreOutOfSpaceOnAPut_SendsNoPlantedValue()
    {
        var store = new CoapTestStore(CoapTestStore.Uploads, maxTotalBytes: 1);
        var server = new CoapProtocolServer(store.Store, Anonymous, new UnitTestCoapRandomSource());
        byte[] put = [0x41, 0x03, 0x00, 0x01, 0xC0, 0xB5, .. "f.txt"u8, 0xFF, .. "abc"u8];

        var sent = await ServeAsync(server, ExchangeLimits.Default, put);

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task ServeAsync_MalformedMessage_SendsNoPlantedValue()
    {
        var server = new CoapProtocolServer(new CoapTestStore().Store, Anonymous, new UnitTestCoapRandomSource());

        var sent = await ServeAsync(server, ExchangeLimits.Default, [0x40, 0x01, 0xBE, 0xEF, 0xFF]);

        AssertNothingPlanted(sent);
    }

    [TestMethod]
    public async Task ServeAsync_MessagePastTheMessageLimit_SendsNoPlantedValue()
    {
        var server = new CoapProtocolServer(new CoapTestStore().Store, Anonymous, new UnitTestCoapRandomSource());
        byte[] put = [0x41, 0x03, 0x00, 0x01, 0xC0, 0xB5, .. "f.txt"u8, 0xFF, .. "abcdefghijklmnopqrstuvwxyz"u8];

        var sent = await ServeAsync(server, ExchangeLimits.Default with { MaxMessageBytes = 10 }, put);

        AssertNothingPlanted(sent);
    }

    // One flow served until the server has sent its one answer.
    private static async Task<IReadOnlyList<byte[]>> ServeAsync(CoapProtocolServer server, ExchangeLimits limits, byte[] datagram)
    {
        await using var flow = new InMemoryDatagramFlow(datagram);
        using var exchange = new CancellationTokenSource();
        var context = CoapProtocolServerTests.Context(new RecordingExchangeLog(), new ManualTimeProvider(), exchange.Token) with { Limits = limits };

        var serving = server.ServeAsync(flow, context);
        var started = DateTime.UtcNow;
        while (flow.SentDatagrams.Count == 0 && DateTime.UtcNow - started < PatienceLimit)
        {
            await Task.Delay(5);
        }

        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);

        return flow.SentDatagrams;
    }
}
