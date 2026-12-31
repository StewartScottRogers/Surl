using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Surl.Content;
using Surl.Cookies;
using Surl.Http3;
using Surl.HttpMessage;
using Surl.HttpServing;
using Surl.Otlp;
using Surl.Protocol.Abstractions;
using Surl.Quic;
using Surl.WebDav;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Protocol.Http;

/// <summary>
/// The <see cref="IQuicApplicationProtocol"/> <see cref="Http3ProtocolServer"/> hands each QUIC
/// connection to once its handshake is complete: it starts the connection's authentication
/// session as an encrypted one, with the TLS 1.3 session QUIC agreed and the client certificate
/// the handshake trusted, if it asked for one, and serves the connection with an
/// <see cref="Http3ConnectionServer"/>, setting and publishing cookies through a <see cref="CookieHandler"/>.
/// </summary>
/// <param name="contentStore">What GET and HEAD serve.</param>
/// <param name="authenticationPolicy">The policy every request is judged by.</param>
/// <param name="cookies">The cookies to set, in the order written.</param>
/// <param name="context">The exchange.</param>
/// <param name="scriptedResponses">The scripted answers (ADR-0201); null for none.</param>
/// <param name="responseHeaders">The extra response fields (ADR-0209); null for none.</param>
/// <param name="openIdProvider">The OpenID provider (ADR-0211); null for none.</param>
/// <param name="webDav">The WebDAV answerer (ADR-0213); null for none.</param>
/// <param name="webDavState">The WebDAV locks a <c>PUT</c> honours while <paramref name="webDav"/> is set; null for none.</param>
/// <param name="eventStreams">The event streams (ADR-0220); null for none.</param>
/// <param name="resumableUploads">The resumable uploads in progress (ADR-0221); null for none.</param>
/// <param name="compressionDictionaries">The compression dictionaries (ADR-0214); null for none.</param>
/// <param name="otlpReceiver">The OTLP/HTTP receiver (ADR-0212); null for none.</param>
/// <param name="dpop">The DPoP requirement (ADR-0223); null for none.</param>
/// <param name="privacyPassIssuer">The Privacy Pass issuer (ADR-0224); null for none.</param>
/// <param name="obliviousGateway">The Oblivious HTTP gateway (ADR-0215); null for none.</param>
/// <param name="privacyPassOrigin">The Privacy Pass origin (ADR-0224): its chosen paths need a token; null for none.</param>
/// <param name="obliviousRelays">The Oblivious HTTP relays (ADR-0215 decision 4); null or empty for none.</param>
/// <param name="clientHintHeaders">The <c>Accept-CH</c> and <c>Critical-CH</c> advertisements (ADR-0226); null for none.</param>
/// <param name="clientHintVariants">The <c>--vary</c> rules (ADR-0226); null for none.</param>
/// <param name="extendedConnectHandlerFactories">Makes each extended <c>CONNECT</c> handler of the connection (ADR-0227); null for none.</param>
internal sealed class Http3ApplicationProtocol(
    ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, IReadOnlyList<CookieDefinition> cookies, ExchangeContext context, ScriptedHttpResponses? scriptedResponses = null, IReadOnlyList<ResponseHeaderDefinition>? responseHeaders = null, OpenIdProviderHost? openIdProvider = null, PropfindAnswerer? webDav = null, ServerSentEventStreams? eventStreams = null, ResumableUploads? resumableUploads = null, CompressionDictionaryRules? compressionDictionaries = null, OtlpReceiver? otlpReceiver = null, DpopRequirement? dpop = null, PrivacyPassIssuerEndpoint? privacyPassIssuer = null, ObliviousGatewayEndpoint? obliviousGateway = null, PrivacyPassOriginRequirement? privacyPassOrigin = null, WebDavState? webDavState = null, IReadOnlyList<ObliviousRelayEndpoint>? obliviousRelays = null, ClientHintHeaderRules? clientHintHeaders = null, ClientHintVariantRules? clientHintVariants = null, IReadOnlyList<Func<ExchangeContext, IHttpAuthenticationSession, IHttp3ExtendedConnectHandler>>? extendedConnectHandlerFactories = null)
    : IQuicApplicationProtocol
{
    private volatile bool hasStarted;

    /// <summary>Whether the handshake completed and the connection was handed over to be served.</summary>
    public bool HasStarted => hasStarted;

    /// <inheritdoc/>
    public async Task ServeAsync(QuicApplicationConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        hasStarted = true;

        // The handshake has already parsed the end-entity certificate and verified its signature,
        // so loading it again cannot fail.
        using var clientCertificate = connection.ClientCertificateChain is { } chain
            ? X509CertificateLoader.LoadCertificate(chain[0].Span)
            : null;

        // Surl.Tls13 numbers its cipher suites by their IANA values, as TlsCipherSuite does.
        var tlsSession = new TlsSession(
            SslProtocols.Tls13, (TlsCipherSuite)(ushort)connection.CipherSuite, connection.ApplicationProtocol, connection.ServerName, clientCertificate)
        {
            EchOutcome = connection.EchOutcome,
            EchOuterServerName = connection.EchOuterServerName,
        };
        var session = authenticationPolicy.StartHttpConnection(tlsSession, LoginExchange.Of(context));
        var providerSession = openIdProvider is null ? session : new OpenIdProviderAuthenticationSession(session, openIdProvider, context);
        var answerer = new HttpRequestAnswerer(context, contentStore, dpop is null ? providerSession : new DpopAuthenticationSession(providerSession, dpop, context, openIdProvider), scriptedResponses: scriptedResponses, webDav: webDav, eventStreams: eventStreams, resumableUploads: resumableUploads, otlpReceiver: otlpReceiver, privacyPassIssuer: privacyPassIssuer, webDavState: webDavState, clientHintVariants: clientHintVariants);
        IHttpRequestHandler handler = openIdProvider is null ? answerer : new OpenIdProviderHandler(answerer, openIdProvider, context);
        handler = privacyPassIssuer is null ? handler : new PrivacyPassDirectoryHandler(handler, answerer, privacyPassIssuer);
        handler = privacyPassOrigin is null ? handler : new PrivacyPassOriginHandler(handler, answerer, privacyPassOrigin);
        handler = compressionDictionaries is null ? handler : new CompressionDictionaryHandler(handler, compressionDictionaries, context.ExchangeId);
        var options = new Http3ServerOptions
        {
            ServerFieldValue = HttpResponseHead.ServerName,
            ExtendedConnectHandlers = [.. (extendedConnectHandlerFactories ?? []).Select(make => make(context, session))],
        };
        IHttpRequestHandler decorated = ClientHintHandler.Wrap(new ResponseHeaderHandler(new CookieHandler(handler, cookies, context), responseHeaders ?? []), clientHintHeaders, clientHintVariants);
        decorated = WrapInOblivious(decorated, answerer, obliviousGateway, obliviousRelays);
        var streamAnswers = new Http3StreamAnswerWriter(decorated, context);
        await new Http3ConnectionServer(streamAnswers, options, context).ServeAsync(connection, cancellationToken);
    }

    // The Oblivious HTTP gateway (ADR-0215) outside every other handler, and the relays outside that, as the HTTP/1.x and HTTP/2 chain has them.
    private static IHttpRequestHandler WrapInOblivious(IHttpRequestHandler decorated, HttpRequestAnswerer answerer, ObliviousGatewayEndpoint? gateway, IReadOnlyList<ObliviousRelayEndpoint>? relays)
    {
        var outermost = gateway is null ? decorated : new ObliviousGatewayHandler(decorated, answerer, gateway);

        return relays is { Count: > 0 } ? new ObliviousRelayHandler(outermost, answerer, relays) : outermost;
    }
}
