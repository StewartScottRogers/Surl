using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Surl.Protocol.Abstractions;

namespace Surl.Networking;

/// <summary>
/// Opens a protocol server's outbound TLS connections to origins over TCP sockets and <see cref="SslStream"/>
/// (ADR-0222, decision 4): resolves, admits and connects exactly as <see cref="SocketOriginConnector"/> does,
/// under the same <see cref="AllowedOriginRule"/> object, then runs a TLS 1.2 or 1.3 client handshake offering
/// ALPN <c>http/1.1</c>, with no client certificate and no renegotiation.
/// </summary>
/// <remarks>
/// With <c>verifyCertificate</c> the certificate must chain to a system root or to one of the given
/// certificates and name the server name (<see cref="TlsServerIdentityCheck"/>); without it any certificate is
/// accepted. A refused certificate or failed handshake is <see cref="OriginConnectionFailure.TlsHandshakeFailed"/>
/// and drops the transport. The timeout covers resolution, every connect attempt and the handshake.
/// </remarks>
public sealed class SocketOriginTlsConnector : IOriginTlsConnector
{
    private readonly AllowedOriginRule rule;
    private readonly IReadOnlyList<X509Certificate2> additionalTrustAnchors;
    private readonly TimeProvider timeProvider;
    private readonly IOriginSockets sockets;

    /// <summary>
    /// Creates the connector.
    /// </summary>
    /// <param name="rule">Which origins may be reached, the one object the TCP connector holds.</param>
    /// <param name="additionalTrustAnchors">Certificates trusted beside the system roots when verifying; <see langword="null"/> for none.</param>
    /// <param name="timeProvider">Times the timeout and chain validity; <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    public SocketOriginTlsConnector(
        AllowedOriginRule rule, IReadOnlyList<X509Certificate2>? additionalTrustAnchors = null, TimeProvider? timeProvider = null)
        : this(rule, additionalTrustAnchors ?? [], timeProvider ?? TimeProvider.System, new SocketOriginSockets())
    {
    }

    /// <summary>
    /// Creates the connector over the given resolution and socket calls.
    /// </summary>
    /// <param name="rule">Which origins may be reached.</param>
    /// <param name="additionalTrustAnchors">Certificates trusted beside the system roots when verifying.</param>
    /// <param name="timeProvider">Times the timeout and chain validity.</param>
    /// <param name="sockets">Resolves names and connects sockets.</param>
    internal SocketOriginTlsConnector(
        AllowedOriginRule rule,
        IReadOnlyList<X509Certificate2> additionalTrustAnchors,
        TimeProvider timeProvider,
        IOriginSockets sockets)
    {
        ArgumentNullException.ThrowIfNull(rule);

        this.rule = rule;
        this.additionalTrustAnchors = additionalTrustAnchors;
        this.timeProvider = timeProvider;
        this.sockets = sockets;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="port"/> is not 1 to 65535.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> cut the connect off.</exception>
    public async ValueTask<IConnection> ConnectAsync(
        string host, int port, string serverName, bool verifyCertificate, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);
        ArgumentException.ThrowIfNullOrEmpty(serverName);
        ArgumentOutOfRangeException.ThrowIfLessThan(port, IPEndPoint.MinPort + 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);

        using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        try
        {
            var addresses = await OriginResolution.ResolveAsync(sockets.ResolveAsync, host, linked.Token);
            var admitted = OriginResolution.AdmittedEndPoints(rule, host, port, addresses);
            var transport = await OriginTransportConnection.ConnectFirstAsync(sockets, host, admitted, linked.Token);

            return await SecureAsync(transport, host, port, serverName, verifyCertificate, linked.Token);
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new OriginConnectionException(
                OriginConnectionFailure.TimedOut, $"Origin {host}:{port} did not finish connecting within {timeout}.");
        }
    }

    private async Task<IConnection> SecureAsync(
        DataTransport transport, string host, int port, string serverName, bool verifyCertificate, CancellationToken cancellationToken)
    {
        var check = new TlsServerIdentityCheck(additionalTrustAnchors, timeProvider);
        var secured = new SslStream(transport.Stream, leaveInnerStreamOpen: false);
        var succeeded = false;

        try
        {
            await secured.AuthenticateAsClientAsync(OptionsFor(serverName, verifyCertificate, check), cancellationToken);
            succeeded = true;

            return new StreamConnection(new UncancelledReadStream(secured), transport.LocalEndPoint, transport.RemoteEndPoint, transport.Control, null, timeProvider);
        }
        catch (Exception exception) when (exception is AuthenticationException or IOException)
        {
            throw new OriginConnectionException(
                OriginConnectionFailure.TlsHandshakeFailed,
                $"The TLS handshake with {host}:{port} as {serverName} failed: {check.Refusal?.ToString() ?? "handshake failed"}.",
                exception);
        }
        finally
        {
            // A failed or cancelled handshake leaves nothing usable: drop the transport at once.
            if (!succeeded)
            {
                transport.ResetAndRelease();
                secured.Dispose();
            }
        }
    }

    private static SslClientAuthenticationOptions OptionsFor(string serverName, bool verifyCertificate, TlsServerIdentityCheck check) =>
        new()
        {
            TargetHost = serverName,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            ApplicationProtocols = [SslApplicationProtocol.Http11],
            CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            AllowRenegotiation = false,
            RemoteCertificateValidationCallback = verifyCertificate ? check.Validate : AcceptAnyCertificate,
        };

    private static bool AcceptAnyCertificate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) => true;
}
