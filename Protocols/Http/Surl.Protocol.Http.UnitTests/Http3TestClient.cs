using System.Security.Cryptography;
using Surl.Content;
using Surl.Cookies;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// The <see cref="Http3TestQuicClient"/> the HTTP server's HTTP/3 tests drive: the server is
/// <see cref="Http3ConnectionServer"/> with <see cref="Http3StreamAnswerWriter"/> over
/// <see cref="HttpRequestAnswerer"/>, ridden by a <see cref="QuicDatagramFlowServer"/>, on a
/// <see cref="ManualTimeProvider"/> that stands still unless a test moves it.
/// </summary>
internal sealed class Http3TestClient(Func<byte[], byte[]>? editClientHello = null) : Http3TestQuicClient(editClientHello)
{
    private CancellationTokenSource? exchangeOrShutdown;

    public ManualTimeProvider Time { get; } = new(HttpServerHarness.Now);

    public RecordingExchangeLog Log { get; } = new();

    /// <summary>
    /// Waits, bounded as <see cref="Http3TestQuicClient.UntilAsync"/> is, until a note satisfying <paramref name="isWanted"/>
    /// is in <see cref="Log"/>, and fails with the notes seen when none comes. A note written by a stream or task
    /// other than the one a test waited for may land after the response, so a test reads it only through this.
    /// </summary>
    public async Task UntilNoteAsync(Func<string, bool> isWanted, CancellationToken cancellationToken)
    {
        try
        {
            await UntilAsync(() => Log.Notes.ToArray().Any(isWanted), cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Assert.Fail("The wanted note never appeared. Notes seen: " + string.Join(" | ", Log.Notes.ToArray()));
        }
    }

    /// <summary>Waits until <see cref="Log"/> holds exactly <paramref name="note"/>; see <see cref="UntilNoteAsync(Func{string, bool}, CancellationToken)"/>.</summary>
    public Task UntilNoteAsync(string note, CancellationToken cancellationToken) =>
        UntilNoteAsync(seen => seen == note, cancellationToken);

    /// <summary>Cancels the exchange, as shutdown or <c>--max-time</c> does.</summary>
    public CancellationTokenSource Exchange { get; } = new();

    /// <summary>Cancels the exchange as shutdown does: <see cref="ExchangeContext.ShutdownToken"/> and the exchange's own token both.</summary>
    public CancellationTokenSource Shutdown { get; } = new();

    /// <summary>A handler that answers in place of <see cref="HttpRequestAnswerer"/>, when a test sets one before starting the server.</summary>
    public IHttpRequestHandler? Handler { get; set; }

    /// <summary>
    /// When a test sets it before starting the server, the server is <see cref="Http3ProtocolServer"/>
    /// with this policy and <see cref="IdleTimeout"/>, as <c>surl --http3</c> composes it, in place of
    /// a hand-built <see cref="QuicDatagramFlowServer"/>.
    /// </summary>
    public IAuthenticationPolicy? ProtocolServerPolicy { get; set; }

    /// <summary>The client-certificate trust check <see cref="Http3ProtocolServer"/> is given; null asks for no client certificate.</summary>
    public Func<IReadOnlyList<ReadOnlyMemory<byte>>, bool>? TrustsClientCertificateChain { get; set; }

    /// <summary>The idle timeout <see cref="Http3ProtocolServer"/> is given.</summary>
    public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The extended CONNECT handler factories <see cref="Http3ProtocolServer"/> is given; null gives it none.</summary>
    public IReadOnlyList<Func<ExchangeContext, IHttpAuthenticationSession, Surl.Http3.IHttp3ExtendedConnectHandler>>? ExtendedConnectHandlerFactories { get; set; }

    /// <summary>The cookies <see cref="Http3ProtocolServer"/> is given to set; null gives it none.</summary>
    public IReadOnlyList<CookieDefinition>? Cookies { get; set; }

    /// <summary>The response header fields <see cref="Http3ProtocolServer"/> is given to add; null gives it none.</summary>
    public IReadOnlyList<ResponseHeaderDefinition>? ResponseHeaders { get; set; }

    /// <summary>Makes the compression dictionaries <see cref="Http3ProtocolServer"/> is given from the content store it serves; null gives it none.</summary>
    public Func<ContentStore, CompressionDictionaryRules>? CompressionDictionaries { get; set; }

    /// <summary>The OpenID provider <see cref="Http3ProtocolServer"/> is given; null gives it none.</summary>
    public OpenIdProviderHost? OpenIdProvider { get; set; }

    /// <summary>The DPoP requirement the server is started with (ADR-0223); <see langword="null"/> for none.</summary>
    public DpopRequirement? Dpop { get; set; }

    /// <summary>The WebDAV answerer <see cref="Http3ProtocolServer"/> is given; null gives it none.</summary>
    public Surl.WebDav.PropfindAnswerer? WebDav { get; set; }

    /// <summary>The WebDAV locks <see cref="Http3ProtocolServer"/> is given; null gives it none.</summary>
    public Surl.WebDav.WebDavState? WebDavState { get; set; }

    /// <summary>The event streams <see cref="Http3ProtocolServer"/> is given; null gives it none.</summary>
    public ServerSentEventStreams? EventStreams { get; set; }

    /// <summary>The OTLP/HTTP receiver the HTTP/3 server is given (ADR-0212); null for none.</summary>
    public Surl.Otlp.OtlpReceiver? OtlpReceiver { get; set; }

    /// <summary>The Privacy Pass issuer the HTTP/3 server is given (ADR-0224); null for none.</summary>
    public PrivacyPassIssuerEndpoint? PrivacyPassIssuer { get; set; }

    /// <summary>The Privacy Pass origin the HTTP/3 server is given (ADR-0224); null for none.</summary>
    public PrivacyPassOriginRequirement? PrivacyPassOrigin { get; set; }

    public ObliviousGatewayEndpoint? ObliviousGateway { get; set; }

    /// <summary>The Oblivious HTTP relays the HTTP/3 server is given (ADR-0215 decision 4); null for none.</summary>
    public IReadOnlyList<ObliviousRelayEndpoint>? ObliviousRelays { get; set; }

    /// <summary>Where the exchange publishes its events; null leaves the context's own publisher.</summary>
    public ISurlEventPublisher? Events { get; set; }

    /// <summary>The fault plan the exchange asks, when a test sets one before starting the server.</summary>
    public IFaultPlan? Faults { get; set; }

    /// <summary>Where the server reports decrypted bytes; null leaves the context's discarding sink.</summary>
    public IDecryptedBytesSink? DecryptedBytes { get; set; }

    /// <summary>
    /// What <see cref="Http3ProtocolServer"/> is given in place of <see cref="Http3TestQuicClient.Flow"/>,
    /// made from it, when a test sets one before starting the server; null gives it the flow itself.
    /// </summary>
    public Func<InMemoryDatagramFlow, IDatagramFlow>? WrapFlow { get; set; }

    /// <summary>Starts the server with <paramref name="limits"/> and a content store holding <c>file.txt</c>.</summary>
    public Task Serve(CancellationToken cancellationToken, ExchangeLimits? limits = null, IContentFileSystem? fileSystem = null, bool allowUploads = false)
    {
        var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Exchange.Token, Shutdown.Token);
        exchangeOrShutdown = cancelled;
        var context = HttpServerHarness.Context(Log, Time, cancelled.Token, limits) with { ShutdownToken = Shutdown.Token };
        if (Faults is { } faults)
        {
            context = context with { Faults = faults };
        }
        if (DecryptedBytes is { } sink)
        {
            context = context with { DecryptedBytes = sink };
        }
        if (Events is { } events)
        {
            context = context with { Events = events };
        }

        var exposure = ContentExposureOptions.ServeEverythingInsideTheRoot with { AllowUploads = allowUploads };
        var store = new ContentStore(HttpServerHarness.Root, fileSystem ?? HttpServerHarness.StandardFileSystem(), exposure);
        if (ProtocolServerPolicy is { } policy)
        {
            Clock = Time;
            Serving = new Http3ProtocolServer(store, policy, [SelfSignedCertificate()], Key, IdleTimeout, TrustsClientCertificateChain, Cookies) { ResponseHeaders = ResponseHeaders, CompressionDictionaries = CompressionDictionaries?.Invoke(store), OpenIdProvider = OpenIdProvider, Dpop = Dpop, WebDav = WebDav, WebDavState = WebDavState, EventStreams = EventStreams, OtlpReceiver = OtlpReceiver, PrivacyPassIssuer = PrivacyPassIssuer, PrivacyPassOrigin = PrivacyPassOrigin, ObliviousGateway = ObliviousGateway, ObliviousRelays = ObliviousRelays, ExtendedConnectHandlerFactories = ExtendedConnectHandlerFactories }.ServeAsync(WrapFlow?.Invoke(Flow) ?? Flow, context);
            return Serving;
        }

        var answerer = Handler ?? new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null));
        var options = new Http3ServerOptions { ServerFieldValue = HttpResponseHead.ServerName };
        return Serve(new Http3ConnectionServer(new Http3StreamAnswerWriter(answerer, context), options, context), Time, cancellationToken);
    }

    /// <summary>Starts the server, completes the handshake, and opens the client's control stream with <paramref name="settings"/> and its two QPACK streams.</summary>
    /// <remarks>
    /// The server grants three unidirectional streams (ADR-0082 decision 4), so a test that opens
    /// another kind of stream passes <paramref name="openQpackStreams"/> false and uses stream 6 or 10.
    /// </remarks>
    public async Task StartAsync(CancellationToken cancellationToken, ExchangeLimits? limits = null, IContentFileSystem? fileSystem = null, bool allowUploads = false, byte[]? settings = null, bool openQpackStreams = true)
    {
        _ = Serve(cancellationToken, limits, fileSystem, allowUploads);
        await OpenAsync(cancellationToken, settings, openQpackStreams);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            exchangeOrShutdown?.Dispose();
            Shutdown.Dispose();
            Exchange.Dispose();
        }

        base.Dispose(disposing);
    }
}
