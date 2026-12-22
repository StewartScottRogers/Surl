using System.Net;
using System.Text;
using Surl.Content;
using Surl.HttpServing;
using Surl.PeerDisclosure;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using static Surl.Extended.Protocol.DnsQuery.DnsTestQueries;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// NFR-019 (ADR-0207 layer 2) for the DNS server (<c>dns</c>, over UDP, TCP, HTTPS and QUIC): behind a refused
/// login, a refused command, a name with no record, a zone folder that fails with an exception carrying
/// <see cref="PlantedPeerSecrets"/>, and every limit refusal, no byte sent to the peer holds a planted path,
/// user name, exception message or version string. DNS sends no version number: the server never answers
/// <c>version.bind</c>.
/// </summary>
[TestClass]
public sealed class PeerDisclosureTests
{
    private const ushort TypeA = 1;
    private const ushort TypeAxfr = 252;
    private const ushort TypeTxt = 16;
    private const ushort OpcodeNotify = 4 << 11;

    public TestContext TestContext { get; set; } = null!;

    private static byte[] Frame(byte[] message) => [(byte)(message.Length >> 8), (byte)message.Length, .. message];

    private static ExchangeContext Context(CancellationToken cancellationToken = default, string scheme = "dns", ExchangeLimits? limits = null) => new(
        1,
        new ListenUrl(scheme, "127.0.0.1", 53).WithBoundPort(53),
        new IPEndPoint(IPAddress.Loopback, 53),
        new IPEndPoint(IPAddress.Loopback, 50000),
        new RecordingExchangeLog(),
        new ManualTimeProvider(),
        cancellationToken)
    {
        Limits = limits ?? ExchangeLimits.Default,
    };

    private static void AssertNoPlantedValue(byte[] sent, string because)
    {
        Assert.IsFalse(PlantedPeerSecrets.ContainsAny(sent), $"{because}: a planted value reached the peer: {Encoding.UTF8.GetString(sent)}");
    }

    private static async Task<byte[]> SendOverTcpAsync(byte[] bytes, DnsZoneSet? zones = null, bool allowZoneTransfer = false, ExchangeLimits? limits = null)
    {
        var connection = new InMemoryConnection([bytes]);

        await new DnsTcpProtocolServer(zones ?? DnsTestZones.LoadExample(), allowZoneTransfer).ServeAsync(connection, Context(limits: limits));

        return connection.WrittenBytes;
    }

    private async Task<byte[]> SendOverUdpAsync(byte[] datagram, DnsZoneSet? zones = null)
    {
        await using var flow = new InMemoryDatagramFlow(datagram, []);
        using var exchange = new CancellationTokenSource();

        var serving = new DnsUdpProtocolServer(zones ?? DnsTestZones.LoadExample()).ServeAsync(flow, Context(exchange.Token));
        await exchange.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => serving);

        return [.. flow.SentDatagrams.SelectMany(sent => sent)];
    }

    private async Task<byte[]> SendOverHttpsAsync(string request, IHttpAuthenticationSession? session = null, ExchangeLimits? limits = null)
    {
        var connection = new InMemoryConnection([Encoding.Latin1.GetBytes(request)]);
        var context = Context(TestContext.CancellationToken, "https", limits);

        await new Http1ConnectionServer(new DnsOverHttpsHandler(DnsTestZones.LoadExample(), context, authentication: session), context).ServeAsync(connection);

        return connection.WrittenBytes;
    }

    private static string PostRequest(byte[] query, string extraFields = "") =>
        $"POST /dns-query HTTP/1.1\r\nHost: dns.test\r\nContent-Type: application/dns-message\r\n{extraFields}Content-Length: {query.Length}\r\nConnection: close\r\n\r\n{Encoding.Latin1.GetString(query)}";

    [TestMethod]
    public async Task AnswerAsync_RefusedLogin_SendsNoPlantedValue()
    {
        var sent = await SendOverHttpsAsync(PostRequest(Query("web.example.test", TypeA)), new ChallengingSession());

        AssertNoPlantedValue(sent, "a refused login");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 401 ");
    }

    [TestMethod]
    [DataRow(TypeAxfr, DisplayName = "a zone transfer nobody allowed")]
    [DataRow(TypeA, DisplayName = "a name in no zone")]
    public async Task ServeAsync_RefusedCommand_SendsNoPlantedValue(ushort type)
    {
        var name = type == TypeAxfr ? "example.test" : "nowhere.invalid";
        var query = Query(name, type);

        AssertNoPlantedValue(await SendOverTcpAsync(Frame(query)), "a refused command over TCP");
        AssertNoPlantedValue(await SendOverUdpAsync(query), "a refused command over UDP");
        AssertNoPlantedValue(await SendOverHttpsAsync(PostRequest(query)), "a refused command over HTTPS");
    }

    [TestMethod]
    public async Task ServeAsync_QueryTheServerDoesNotImplement_SendsNoPlantedValue()
    {
        var query = Query("web.example.test", TypeA, flags: OpcodeNotify);

        AssertNoPlantedValue(await SendOverTcpAsync(Frame(query)), "an unimplemented opcode over TCP");
        AssertNoPlantedValue(await SendOverUdpAsync(query), "an unimplemented opcode over UDP");
        AssertNoPlantedValue(await SendOverHttpsAsync(PostRequest(query)), "an unimplemented opcode over HTTPS");
    }

    [TestMethod]
    public async Task ServeAsync_MalformedQuery_SendsNoPlantedValue()
    {
        byte[] malformed = [0xBE, 0xEF, 0x01, 0x00, 0x00, 0x05, 0x00];

        AssertNoPlantedValue(await SendOverTcpAsync(Frame(malformed)), "a malformed query over TCP");
        AssertNoPlantedValue(await SendOverUdpAsync(malformed), "a malformed query over UDP");
        AssertNoPlantedValue(await SendOverHttpsAsync(PostRequest(malformed)), "a malformed query over HTTPS");
    }

    [TestMethod]
    [DataRow("nowhere.example.test", TypeA, DisplayName = "a name with no record")]
    [DataRow("web.example.test", TypeTxt, DisplayName = "a type the name has none of")]
    public async Task ServeAsync_NameWithNoRecord_SendsNoPlantedValue(string name, ushort type)
    {
        var query = Query(name, type);

        AssertNoPlantedValue(await SendOverTcpAsync(Frame(query)), "a name with no record over TCP");
        AssertNoPlantedValue(await SendOverUdpAsync(query), "a name with no record over UDP");
        AssertNoPlantedValue(await SendOverHttpsAsync(PostRequest(query)), "a name with no record over HTTPS");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a folder that cannot be listed")]
    [DataRow(true, DisplayName = "a folder whose every lookup fails")]
    public async Task LoadAsync_ZoneFolderFailingWithPlantedValues_LeavesTheServedZonesAnsweringWithNoPlantedValue(bool failsEverywhere)
    {
        var zones = DnsTestZones.LoadExample();
        var memory = new InMemoryContentFileSystem(TimeProvider.System);
        var failing = new UnitTestPlantedFailureContentFileSystem(memory, failsEverywhere);

        var failure = await Assert.ThrowsExactlyAsync<IOException>(() => new DnsZoneFolder(failing, InMemoryContentFileSystem.RootPath).LoadAsync(zones));
        StringAssert.Contains(failure.Message, PlantedPeerSecrets.ExceptionMessage);
        var query = Query("web.example.test", TypeA);

        AssertNoPlantedValue(await SendOverTcpAsync(Frame(query), zones), "a zone folder that failed to load, over TCP");
        AssertNoPlantedValue(await SendOverUdpAsync(query, zones), "a zone folder that failed to load, over UDP");
    }

    [TestMethod]
    public async Task ServeAsync_QueryPastTheMessageLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxMessageBytes = 20 };
        var query = Query("web.example.test", TypeA);

        AssertNoPlantedValue(await SendOverTcpAsync(Frame(query), limits: limits), "a limit refusal over TCP");
        AssertNoPlantedValue(await SendOverHttpsAsync(PostRequest(query), limits: limits), "a limit refusal over HTTPS");
    }

    [TestMethod]
    public async Task ServeAsync_HeadPastTheLimit_SendsNoPlantedValue()
    {
        var limits = ExchangeLimits.Default with { MaxRequestHeadBytes = 100 };

        var sent = await SendOverHttpsAsync(PostRequest(Query("web.example.test", TypeA), "X-Padding: " + new string('p', 100) + "\r\n"), limits: limits);

        AssertNoPlantedValue(sent, "a limit refusal");
        StringAssert.StartsWith(Encoding.UTF8.GetString(sent), "HTTP/1.1 4");
    }

    [TestMethod]
    public async Task ServeAsync_QuicStreamTheServerFails_ClosesWithAnErrorCodeAndNoPlantedValue()
    {
        using var client = new DnsOverQuicTestClient();
        client.Serve(new DnsOverQuicConnectionServer(new DnsQueryAnswerer(DnsTestZones.LoadExample()), Context(TestContext.CancellationToken, "dns")), TestContext.CancellationToken, maxStreamsUni: 1);
        await client.CompleteHandshakeAsync(TestContext.CancellationToken);

        client.SendQuery(2, Query("web.example.test", TypeA));
        await client.FinishAsync(TestContext.CancellationToken);

        Assert.AreEqual((ulong)DnsOverQuicErrorCode.ProtocolError, client.CloseCode);
        foreach (var close in client.OneRttFrames<QuicConnectionCloseFrame>())
        {
            AssertNoPlantedValue(close.ReasonPhrase.ToArray(), "a failed QUIC connection's close reason");
        }

        AssertNoPlantedValue(client.StreamSent(0).Data, "a failed QUIC connection's streams");
    }
    private sealed class ChallengingSession : IHttpAuthenticationSession
    {
        public ValueTask<HttpAuthenticationVerdict> JudgeAsync(HttpAuthenticationRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new HttpAuthenticationVerdict(HttpAuthenticationOutcome.Challenge, ["Basic realm=\"surl\""], null));
    }
}
