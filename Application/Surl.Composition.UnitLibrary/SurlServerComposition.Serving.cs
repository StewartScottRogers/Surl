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
    // How the proxies reach origins, over the rule --proxy-allow-origin and the proxy listen URLs make
    // (ADR-0088 decision 2); the host's seam when it gives one.
    private static IOriginConnector ComposeOriginConnector(
        SurlCommandLine commandLine, SurlServerCompositionSeams seams, BoundProxyEndPoints boundProxyEndPoints)
    {
        var rule = ProxyComposition.ComposeAllowedOriginRule(commandLine, boundProxyEndPoints);
        return CreateOriginConnector(seams, rule);
    }

    // The host's seam when it gives one, else a socket connector on the one clock; the SSH forwarding takes its own over its own rule.
    private static IOriginConnector CreateOriginConnector(SurlServerCompositionSeams seams, AllowedOriginRule rule) =>
        seams.CreateOriginConnector is { } create ? create(rule) : new SocketOriginConnector(rule, seams.TimeProvider);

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
        Surl.WebDav.PropfindAnswerer? webDav = null)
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

        quicCertificateSource.Certificate = tls.QuicCertificate;
        quicCertificateSource.ClientTrustAnchors = tls.ClientTrustAnchors;
        IProtocolServer[] served = commandLine.Http3 && tls.QuicCertificate is { } quicCertificate
            ? [.. servers, ComposeHttp3ProtocolServer(commandLine, stores.Content, authentication.SchemePolicies.For("https"), quicCertificate, tls.ClientTrustAnchors, seams.TimeProvider, scriptedResponses, openIdProvider, webDav)]
            : servers;
        return new SurlServerStart(
            null, new ComposedServing(commandLine, seams, served, authentication, instruments, stores, tls, dataDirectoryLock, boundProxyEndPoints));
    }

    // --http3: the HTTP/3 server on every https listen URL's UDP side, sharing the scheme with the
    // HTTP server's https registration, so the engine binds both on one port (ADR-0082, decision 6).
    // With --cacert its handshakes require a client certificate chaining to those anchors (BL-741).
    private static Http3ProtocolServer ComposeHttp3ProtocolServer(
        SurlCommandLine commandLine,
        ContentStore contentStore,
        IAuthenticationPolicy policy,
        QuicServerCertificate quicCertificate,
        IReadOnlyList<X509Certificate2> clientTrustAnchors,
        TimeProvider timeProvider,
        ScriptedHttpResponses? scriptedResponses,
        OpenIdProviderHost? openIdProvider,
        Surl.WebDav.PropfindAnswerer? webDav) =>
        new(
            contentStore,
            policy,
            quicCertificate.Chain,
            quicCertificate.Key,
            ComposeConnectionLimits(commandLine).IdleTimeout,
            clientTrustAnchors.Count == 0 ? null : new QuicClientCertificateTrust(clientTrustAnchors, timeProvider).Trusts,
            commandLine.Cookies)
        {
            ScriptedResponses = scriptedResponses,
            ResponseHeaders = ComposeResponseHeaders(commandLine),
            OpenIdProvider = openIdProvider,
            WebDav = webDav,
        };

    /// <summary>The HTTP servers' own form of every <c>--add-header</c>, in command-line order (ADR-0209).</summary>
    private static ResponseHeaderDefinition[] ComposeResponseHeaders(SurlCommandLine commandLine) =>
        [.. commandLine.ResponseHeaders.Select(header => new ResponseHeaderDefinition(header.PathPattern, header.Name, header.Value))];
}
