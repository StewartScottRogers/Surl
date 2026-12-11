using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Surl.Content;
using Surl.Http2;
using Surl.Http3;
using Surl.OpenIdProvider;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// The exchange log of an HTTP server with an OpenID provider holds neither the body of a request to a claimed path nor
/// the body of its response, over HTTP/1.1, HTTP/2 and HTTP/3, and logs every other path as before (ADR-0211, decision 2;
/// ADR-0182, amendment 38). The log is what the engine writes: received bytes through the server's redactor and sent bytes
/// through it too.
/// </summary>
[TestClass]
public sealed class OpenIdProviderExchangeLogTests
{
    private const string PlantedSecret = "planted-verifier-7731";
    private const string TokenBody = "grant_type=client_credentials&code_verifier=" + PlantedSecret;
    private static readonly string BasicClient = "Basic " + Convert.ToBase64String("app:s3cret"u8);
    private static readonly ExchangeRedactionContext RedactionContext = new(1, "http");

    public TestContext TestContext { get; set; } = null!;

    private static (OpenIdProviderHost Provider, ManualTimeProvider Clock) Provider()
    {
        var clock = new ManualTimeProvider(Now);
        var clients = new OAuth2ClientBook();
        clients.Add("app", "s3cret");
        var tokens = new OAuth2TokenBook(clock, new CryptographicProviderRandom());

        return (new OpenIdProviderHost(new ClientCredentialsTokenEndpoint(clients, tokens, 3600), tokens), clock);
    }

    private static HttpProtocolServer Server(OpenIdProviderHost? provider) =>
        new(new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy(), false, [])
        {
            OpenIdProvider = provider,
        };

    // Writes the log of one connection as the engine does: the received bytes redacted, and the sent bytes shown to the
    // redactor and then redacted when it can.
    private static string Log(HttpProtocolServer server, byte[] received, byte[] sent)
    {
        var redactor = server.CreateRedactor(RedactionContext);
        var output = new ArrayBufferWriter<byte>();
        redactor.Redact(received, output);
        redactor.Flush(output);
        redactor.ObserveSent(sent);
        ((ISentBytesRedactor)redactor).RedactSent(sent, output);

        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private static string IssuedToken(byte[] written) =>
        Regex.Match(Encoding.Latin1.GetString(written), "\"access_token\":\"([^\"]+)\"").Groups[1].Value;

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] TokenRequest() => Ascii(
        $"POST /oauth2/token HTTP/1.1\r\nHost: 127.0.0.1:18050\r\nAuthorization: {BasicClient}\r\n"
        + $"Content-Type: application/x-www-form-urlencoded\r\nContent-Length: {TokenBody.Length}\r\n\r\n{TokenBody}");

    [TestMethod]
    public async Task Log_Http1TokenExchange_HoldsNeitherTheRequestSecretNorTheIssuedToken()
    {
        var (provider, _) = Provider();
        var server = Server(provider);
        var connection = new InMemoryConnection(RecordedFixture.Whole(TokenRequest()));
        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        var token = IssuedToken(connection.WrittenBytes);

        var logged = Log(server, TokenRequest(), connection.WrittenBytes);

        Assert.IsNotEmpty(token);
        Assert.DoesNotContain(PlantedSecret, logged);
        Assert.DoesNotContain(token, logged);
        StringAssert.Contains(logged, "POST /oauth2/token HTTP/1.1");
        StringAssert.Contains(logged, "HTTP/1.1 200 ");
        StringAssert.Contains(logged, "\r\n\r\n****");
    }

    [TestMethod]
    public async Task Log_Http1UnclaimedPath_IsLoggedAsBefore()
    {
        var (provider, _) = Provider();
        var server = Server(provider);
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n");
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));
        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var logged = Log(server, request, connection.WrittenBytes);

        Assert.AreEqual(Encoding.Latin1.GetString(request) + Encoding.Latin1.GetString(connection.WrittenBytes), logged);
        StringAssert.EndsWith(logged, FileBody);
    }

    [TestMethod]
    public async Task Log_Http1ClaimedAndUnclaimedRequestsOnOneConnection_WithholdsOnlyTheClaimedBodies()
    {
        var (provider, _) = Provider();
        var server = Server(provider);
        var request = Ascii("GET /file.txt HTTP/1.1\r\nHost: 127.0.0.1:18050\r\n\r\n").Concat(TokenRequest()).ToArray();
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));
        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var logged = Log(server, request, connection.WrittenBytes);

        Assert.DoesNotContain(PlantedSecret, logged);
        Assert.DoesNotContain(IssuedToken(connection.WrittenBytes), logged);
        StringAssert.Contains(logged, FileBody);
    }

    [TestMethod]
    public async Task Log_WithNoProvider_TheSameBodiesAreLoggedAsBefore()
    {
        var server = Server(null);
        var connection = new InMemoryConnection(RecordedFixture.Whole(TokenRequest()));
        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var logged = Log(server, TokenRequest(), connection.WrittenBytes);

        StringAssert.Contains(logged, PlantedSecret);
    }

    [TestMethod]
    public async Task Log_Http2TokenExchange_HoldsNeitherTheRequestSecretNorTheIssuedToken()
    {
        var (provider, _) = Provider();
        var server = Server(provider);
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Headers(1, Http2TestClient.RequestFields("POST", "/oauth2/token", ("authorization", BasicClient), ("content-type", "application/x-www-form-urlencoded"), ("content-length", TokenBody.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))), endStream: false),
            Http2TestClient.Data(1, TokenBody, endStream: true));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));
        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));
        var token = IssuedToken(Http2TestClient.Responses(connection.WrittenBytes)[1].BodyText is { } text ? Encoding.Latin1.GetBytes(text) : []);

        var logged = Log(server, request, connection.WrittenBytes);

        Assert.IsNotEmpty(token);
        Assert.DoesNotContain(PlantedSecret, logged);
        Assert.DoesNotContain(token, logged);
    }

    [TestMethod]
    public async Task Log_Http2UnclaimedPath_KeepsTheBody()
    {
        var (provider, _) = Provider();
        var server = Server(provider);
        var client = new Http2TestClient();
        var request = Http2TestClient.Concat(Http2TestClient.Start(), client.Get(1, "/file.txt", true));
        var connection = new InMemoryConnection(RecordedFixture.Whole(request));
        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), TestContext.CancellationToken));

        var logged = Log(server, request, connection.WrittenBytes);

        StringAssert.Contains(logged, FileBody);
    }

    [TestMethod]
    public async Task Log_Http3TokenExchange_HoldsNeitherTheRequestSecretNorTheIssuedToken()
    {
        var (provider, _) = Provider();
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var redactor = new Http3ProtocolServer(
            new ContentStore(Root, StandardFileSystem(), ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy(), [], key, TimeSpan.Zero)
        {
            OpenIdProvider = provider,
        }.CreateRedactor(RedactionContext);
        var log = new EngineLikeLog(redactor);
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), OpenIdProvider = provider, DecryptedBytes = log };
        await client.StartAsync(TestContext.CancellationToken);

        client.Send(0, [.. client.Request("POST", "/oauth2/token", ("authorization", BasicClient), ("content-type", "application/x-www-form-urlencoded")), .. Http3TestClient.Frame(Http3FrameType.Data, Ascii(TokenBody))], fin: true);
        await client.UntilAsync(() => client.HasEnded(0), TestContext.CancellationToken);

        var token = IssuedToken(Encoding.Latin1.GetBytes(client.Response(0).BodyText));
        Assert.IsNotEmpty(token);
        Assert.DoesNotContain(PlantedSecret, log.Text);
        Assert.DoesNotContain(token, log.Text);
        Assert.IsTrue(log.Saw(received: true), "the request was logged");
        Assert.IsTrue(log.Saw(received: false), "the response was logged");
    }

    [TestMethod]
    public void RedactSent_H2cUpgradeThenAClaimedStream_WithholdsTheAnswersDataFromTheChunkAfterThe101()
    {
        var (provider, _) = Provider();
        var redactor = (ISentBytesRedactor)Server(provider).CreateRedactor(RedactionContext);
        var output = new ArrayBufferWriter<byte>();
        var client = new Http2TestClient();
        var upgrade = "GET / HTTP/1.1\r\nHost: h\r\nConnection: Upgrade, HTTP2-Settings\r\nUpgrade: h2c\r\nHTTP2-Settings: AAMAAABk\r\n\r\n"u8.ToArray();
        var h2Request = Http2TestClient.Concat(
            Http2TestClient.Start(),
            client.Headers(3, Http2TestClient.RequestFields("POST", "/oauth2/token"), endStream: false),
            Http2TestClient.Data(3, TokenBody, endStream: true));
        var answer = Http2FrameEncoder.Encode(new Http2DataFrame(3, "{\"access_token\":\"tok-planted\"}"u8.ToArray(), true));
        var switching = "HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: h2c\r\n\r\n"u8.ToArray();

        redactor.Redact(upgrade, output);
        redactor.ObserveSent(switching);
        redactor.RedactSent(switching, output);
        redactor.Redact(h2Request, output);
        redactor.ObserveSent(answer);
        redactor.RedactSent(answer, output);
        var logged = Encoding.Latin1.GetString(output.WrittenSpan);

        Assert.DoesNotContain("tok-planted", logged);
        Assert.DoesNotContain(PlantedSecret, logged);
        StringAssert.Contains(logged, "HTTP/1.1 101 Switching Protocols");
    }

    // The decrypted-bytes sink of the engine, as far as these tests need: it writes what its redactor lets through.
    private sealed class EngineLikeLog(IReceivedBytesRedactor redactor) : IDecryptedBytesSink
    {
        private readonly object gate = new();
        private readonly StringBuilder text = new();
        private bool sawReceived;
        private bool sawSent;

        public string Text
        {
            get
            {
                lock (gate)
                {
                    return text.ToString();
                }
            }
        }

        public bool Saw(bool received)
        {
            lock (gate)
            {
                return received ? sawReceived : sawSent;
            }
        }

        public void Received(ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes) =>
            Write(true, layer, streamId, bytes, (sink, id, span, output) => sink.RedactStream(id, span, output));

        public void ReceivedFramePayload(ExchangeBytesLayer layer, long streamId, ReadOnlySpan<byte> bytes) =>
            Write(true, layer, streamId, bytes, (sink, id, span, output) => ((IStreamlessAndFramePayloadReceivedBytesRedactor)sink).RedactFramePayload(id, span, output));

        public void Sent(ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes) =>
            Write(false, layer, streamId, bytes, (sink, id, span, output) => sink.RedactSentStream(id, span, output));

        public void SentFramePayload(ExchangeBytesLayer layer, long streamId, ReadOnlySpan<byte> bytes) =>
            Write(false, layer, streamId, bytes, (sink, id, span, output) => sink.RedactSentFramePayload(id, span, output));

        private delegate void Redaction(IStreamSentBytesRedactor sink, long streamId, ReadOnlySpan<byte> bytes, ArrayBufferWriter<byte> output);

        private void Write(bool isReceived, ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes, Redaction redaction)
        {
            var output = new ArrayBufferWriter<byte>();
            lock (gate)
            {
                if (layer == ExchangeBytesLayer.Decrypted && streamId is long id)
                {
                    redaction((IStreamSentBytesRedactor)redactor, id, bytes, output);
                    bytes = output.WrittenSpan;
                }

                text.Append(Encoding.Latin1.GetString(bytes));
                sawReceived |= isReceived;
                sawSent |= !isReceived;
            }
        }
    }
}
