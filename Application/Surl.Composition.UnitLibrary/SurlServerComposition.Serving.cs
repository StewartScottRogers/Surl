using System.Net;
using System.Security.Cryptography.X509Certificates;
using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Content;
using Surl.Core;
using Surl.Extended.Protocol.Amqp0;
using Surl.Extended.Protocol.AzureStorage;
using Surl.Extended.Protocol.Coap;
using Surl.Extended.Protocol.DnsQuery;
using Surl.Extended.Protocol.GoogleCloudStorage;
using Surl.Extended.Protocol.Kafka;
using Surl.Extended.Protocol.McpServer;
using Surl.Extended.Protocol.Mqtt5;
using Surl.Extended.Protocol.OciRegistry;
using Surl.Extended.Protocol.Redis;
using Surl.Extended.Protocol.S3;
using Surl.Extended.Protocol.SocketIo;
using Surl.Kerberos;
using Surl.MailStore;
using Surl.MessageBus;
using Surl.Networking;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;
using Surl.Protocol.Ldap;
using Surl.TlsSrp;
using OpenIdProviderHost = Surl.OpenIdProvider.OpenIdProvider;

namespace Surl.Composition;

public static partial class SurlServerComposition
{
    // The host's seam when it gives one, else a socket connector on the one clock; the SSH forwarding takes its own over its own rule.
    private static IOriginConnector CreateOriginConnector(SurlServerCompositionSeams seams, AllowedOriginRule rule) =>
        seams.CreateOriginConnector is { } create ? create(rule) : new SocketOriginConnector(rule, seams.TimeProvider);

    // The same for the Oblivious DoH proxy's https hop (ADR-0222 decision 4).
    private static IOriginTlsConnector CreateOriginTlsConnector(SurlServerCompositionSeams seams, AllowedOriginRule rule) =>
        seams.CreateOriginTlsConnector is { } create ? create(rule) : new SocketOriginTlsConnector(rule, timeProvider: seams.TimeProvider);

    private static SurlServerStart ComposeServing(
        SurlCommandLine commandLine,
        SurlServerCompositionSeams seams,
        IProtocolServer[] servers,
        Func<TlsSrpAccounts?, ComposedStores> composeStores,
        ComposedAuthentication authentication,
        EventStreamAndFaultPlan instruments,
        QuicCertificateSource quicCertificateSource,
        IDisposable? dataDirectoryLock,
        BoundProxyEndPoints boundProxyEndPoints,
        ScriptedHttpResponses? scriptedResponses = null,
        OpenIdProviderHost? openIdProvider = null,
        Surl.WebDav.PropfindAnswerer? webDav = null,
        ServerSentEventStreams? eventStreams = null,
        ResumableUploads? resumableUploads = null,
        Surl.Protocol.Http.DpopRequirement? dpop = null,
        Surl.Protocol.Http.PrivacyPassIssuerEndpoint? privacyPassIssuer = null,
        Surl.Protocol.Http.PrivacyPassOriginRequirement? privacyPassOrigin = null,
        Surl.WebDav.WebDavState? webDavState = null,
        MasqueTunnelComposition? masqueTunnel = null,
        WireGuardTunnelComposition? wireGuard = null,
        Surl.Protocol.Http.ObliviousGatewayEndpoint? obliviousGateway = null,
        IReadOnlyList<Surl.Protocol.Http.ObliviousRelayEndpoint>? obliviousRelays = null,
        Surl.Protocol.Http.CompressionDictionaryRules? compressionDictionaries = null,
        Surl.Otlp.OtlpReceiver? otlpReceiver = null,
        Func<ExchangeContext, IHttpAuthenticationSession, Surl.Http3.IHttp3ExtendedConnectHandler>? webSocketHttp3Handler = null)
    {
        ServerTlsComposition tls;
        try
        {
            tls = ServerTlsComposition.Compose(
                commandLine, seams.TimeProvider, seams.ReadStartFile, intermediateStoreLeases: seams.IntermediateStoreLeases);
        }
        catch (TlsFileLoadException failure)
        {
            var (exitCode, lines) = ServerTlsComposition.DescribeTlsFileFailure(failure, commandLine.CaCertificateFile);
            return Refuse(exitCode, lines);
        }
        catch (TlsSrpAccountsException failure)
        {
            return Refuse(failure.ExitCode, failure.Message);
        }

        if (CoapsDtlsCertificate.FindRefusal(commandLine, tls.QuicCertificate) is { } certificateRefusal)
        {
            tls.Dispose();
            return Refuse(SurlExitCode.CertificateProblem, certificateRefusal);
        }

        var stores = composeStores(tls.Settings?.TlsSrpAccounts);

        masqueTunnel?.TlsUpgrader.Use(tls.Settings);
        wireGuard?.TlsUpgrader.Use(tls.Settings);
        quicCertificateSource.Certificate = tls.QuicCertificate;
        quicCertificateSource.ClientTrustAnchors = tls.ClientTrustAnchors;
        IProtocolServer[] served = commandLine.Http3 && tls.QuicCertificate is { } quicCertificate
            ? [.. servers, ComposeHttp3ProtocolServer(commandLine, stores.Content, authentication.SchemePolicies.For("https"), quicCertificate, tls.ClientTrustAnchors, seams.TimeProvider, scriptedResponses, openIdProvider, webDav, eventStreams, resumableUploads, dpop, privacyPassIssuer, privacyPassOrigin, webDavState, obliviousGateway, obliviousRelays, compressionDictionaries, otlpReceiver, webSocketHttp3Handler)]
            : servers;
        return new SurlServerStart(
            null, new ComposedServing(commandLine, seams, served, authentication, instruments, stores, tls, dataDirectoryLock, boundProxyEndPoints) { PrivacyPassIssuer = privacyPassIssuer, MasqueTunnel = masqueTunnel, WireGuard = wireGuard });
    }

    // --http3: the HTTP/3 server on every https listen URL's UDP side, sharing the scheme with the
    // HTTP server's https registration, so the engine binds both on one port (ADR-0082, decision 6).
    // With --cacert its handshakes require a client certificate chaining to those anchors (BL-741).
    internal static Http3ProtocolServer ComposeHttp3ProtocolServer(
        SurlCommandLine commandLine,
        ContentStore contentStore,
        IAuthenticationPolicy policy,
        QuicServerCertificate quicCertificate,
        IReadOnlyList<X509Certificate2> clientTrustAnchors,
        TimeProvider timeProvider,
        ScriptedHttpResponses? scriptedResponses,
        OpenIdProviderHost? openIdProvider,
        Surl.WebDav.PropfindAnswerer? webDav,
        ServerSentEventStreams? eventStreams,
        ResumableUploads? resumableUploads = null,
        Surl.Protocol.Http.DpopRequirement? dpop = null,
        Surl.Protocol.Http.PrivacyPassIssuerEndpoint? privacyPassIssuer = null,
        Surl.Protocol.Http.PrivacyPassOriginRequirement? privacyPassOrigin = null,
        Surl.WebDav.WebDavState? webDavState = null,
        Surl.Protocol.Http.ObliviousGatewayEndpoint? obliviousGateway = null,
        IReadOnlyList<Surl.Protocol.Http.ObliviousRelayEndpoint>? obliviousRelays = null,
        Surl.Protocol.Http.CompressionDictionaryRules? compressionDictionaries = null,
        Surl.Otlp.OtlpReceiver? otlpReceiver = null,
        Func<ExchangeContext, IHttpAuthenticationSession, Surl.Http3.IHttp3ExtendedConnectHandler>? webSocketHttp3Handler = null) =>
        new(
            contentStore,
            policy,
            quicCertificate.Chain,
            quicCertificate.Key,
            ComposeConnectionLimits(commandLine).IdleTimeout,
            clientTrustAnchors.Count == 0 ? null : new QuicClientCertificateTrust(clientTrustAnchors, timeProvider).Trusts,
            commandLine.Cookies)
        {
            EchKeys = quicCertificate.EchKeys,
            ScriptedResponses = scriptedResponses,
            ResponseHeaders = ComposeResponseHeaders(commandLine),
            ClientHintHeaders = ComposeClientHintHeaders(commandLine),
            ClientHintVariants = ComposeClientHintVariants(commandLine),
            OpenIdProvider = openIdProvider,
            WebDav = webDav,
            WebDavState = webDavState,
            EventStreams = eventStreams,
            ResumableUploads = resumableUploads,
            Dpop = dpop,
            PrivacyPassIssuer = privacyPassIssuer,
            PrivacyPassOrigin = privacyPassOrigin,
            ObliviousGateway = obliviousGateway,
            ObliviousRelays = obliviousRelays,
            CompressionDictionaries = compressionDictionaries,
            OtlpReceiver = otlpReceiver,
            ExtendedConnectHandlerFactories = webSocketHttp3Handler is null ? null : [webSocketHttp3Handler],
        };

    /// <summary>The HTTP servers' own form of every <c>--accept-ch</c> and <c>--critical-ch</c> item; null when neither was given (ADR-0226).</summary>
    private static Surl.Protocol.Http.ClientHintHeaderRules? ComposeClientHintHeaders(SurlCommandLine commandLine) =>
        commandLine.AcceptClientHints.Count == 0 && commandLine.CriticalClientHints.Count == 0
            ? null
            : new(
                [.. commandLine.AcceptClientHints.Select(item => new Surl.Protocol.Http.ClientHintHeaderRule(item.PathPattern, item.Hints))],
                [.. commandLine.CriticalClientHints.Select(item => new Surl.Protocol.Http.ClientHintHeaderRule(item.PathPattern, item.Hints))]);

    /// <summary>The HTTP servers' own form of every <c>--vary</c> rule, in command-line order; null when none was given (ADR-0226).</summary>
    private static Surl.Protocol.Http.ClientHintVariantRules? ComposeClientHintVariants(SurlCommandLine commandLine) =>
        commandLine.ClientHintVariants.Count == 0
            ? null
            : new([.. commandLine.ClientHintVariants.Select(rule => new Surl.Protocol.Http.ClientHintVariantRule(rule.PathPattern, rule.Field, rule.ValuePattern, rule.File))]);

    /// <summary>The HTTP servers' own form of every <c>--add-header</c>, in command-line order (ADR-0209).</summary>
    private static ResponseHeaderDefinition[] ComposeResponseHeaders(SurlCommandLine commandLine) =>
        [.. commandLine.ResponseHeaders.Select(header => new ResponseHeaderDefinition(header.PathPattern, header.Name, header.Value))];
}
