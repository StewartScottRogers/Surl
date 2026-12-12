using System.Globalization;
using System.Text;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// An Oblivious DoH proxy (RFC 9230 sections 4 and 11; ADR-0222 decision 4): it forwards a sealed query it never reads to a
/// target over <c>https</c>, through <see cref="IOriginTlsConnector"/>, and returns the target's answer unchanged. The request it
/// sends carries only <c>Host</c>, <c>Content-Type</c>, <c>Accept</c>, <c>Content-Length</c> and <c>Connection</c>, so nothing the client
/// sent that could identify it, and nothing it did not send, reaches the target. Which targets may be reached is the connector's
/// <see cref="AllowedOriginRule"/>: a target it refuses is <c>403</c>. One connection per request; no reuse.
/// </summary>
/// <param name="connector">The outbound TLS seam.</param>
/// <param name="timeProvider">The clock the timeout is measured on.</param>
/// <param name="trustAnyCertificate"><see langword="true"/> to accept any target certificate; the default verifies it.</param>
/// <param name="timeout">How long connecting, sending and reading the answer may take together; <see cref="DefaultTimeout"/> when <see langword="null"/>.</param>
public sealed class ObliviousDohProxy(IOriginTlsConnector connector, TimeProvider timeProvider, bool trustAnyCertificate = false, TimeSpan? timeout = null)
{
    /// <summary>The path the proxy is served at (RFC 9230 defines none; the convention of deployed proxies).</summary>
    public const string Path = "/odoh-proxy";

    /// <summary>How long a relay may take when no timeout is given.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    private static readonly HttpStatus BadGateway = new(502, "Bad Gateway");
    private static readonly HttpStatus GatewayTimeout = new(504, "Gateway Timeout");

    private readonly IOriginTlsConnector connector = connector ?? throw new ArgumentNullException(nameof(connector));
    private readonly TimeProvider timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    private readonly TimeSpan timeout = timeout ?? DefaultTimeout;

    /// <summary>Forwards <paramref name="body"/> to <paramref name="target"/> and returns what the target answered, or why it could not.</summary>
    /// <param name="target">The target.</param>
    /// <param name="body">The sealed query, unchanged.</param>
    /// <param name="cancellationToken">The exchange's cancellation token.</param>
    /// <returns>The relayed answer; never throws for a target that cannot be reached.</returns>
    public async Task<ObliviousDohProxyResult> RelayAsync(ObliviousDohProxyTarget target, byte[] body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(body);
        using var timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            return await ExchangeAsync(target, body, linked.Token);
        }
        catch (OriginConnectionException failure)
        {
            return FromFailure(failure.Failure);
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return Failed(GatewayTimeout, "connection_timeout");
        }
        catch (IOException)
        {
            return Failed(BadGateway, "http_response_incomplete");
        }
    }

    private async Task<ObliviousDohProxyResult> ExchangeAsync(ObliviousDohProxyTarget target, byte[] body, CancellationToken cancellationToken)
    {
        await using var connection = await connector.ConnectAsync(target.Host, target.Port, target.Host, !trustAnyCertificate, timeout, cancellationToken);
        await connection.WriteAsync(RequestBytes(target, body), cancellationToken);
        var reply = await ReadReplyAsync(connection, cancellationToken);

        return reply.State == ObliviousDohTargetReplyState.Complete
            ? new ObliviousDohProxyResult(reply.Status!, reply.ContentType, reply.Body!, "surl; received-status=" + reply.Status!.Code.ToString(CultureInfo.InvariantCulture))
            : Failed(BadGateway, "http_response_incomplete");
    }

    // RFC 9230 section 4.5: nothing of the client's goes on, and the proxy adds no field of its own.
    private static byte[] RequestBytes(ObliviousDohProxyTarget target, byte[] body)
    {
        var head = $"POST {target.Path} HTTP/1.1\r\nHost: {target.HostField}\r\nContent-Type: {DnsOverHttpsHandler.ObliviousMediaType}\r\nAccept: {DnsOverHttpsHandler.ObliviousMediaType}\r\nContent-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n";

        return [.. Encoding.ASCII.GetBytes(head), .. body];
    }

    private static async Task<ObliviousDohTargetReply> ReadReplyAsync(IConnection connection, CancellationToken cancellationToken)
    {
        var buffer = new byte[ObliviousDohTargetReply.MaxLength];
        var length = 0;
        var isClosed = false;
        while (true)
        {
            var reply = ObliviousDohTargetReply.Read(buffer.AsSpan(0, length), isClosed);
            if (reply.State != ObliviousDohTargetReplyState.NeedsMore)
            {
                return reply;
            }

            var read = await connection.ReadAsync(buffer.AsMemory(length), cancellationToken);
            isClosed = read == 0;
            length += read;
        }
    }

    private static ObliviousDohProxyResult FromFailure(OriginConnectionFailure failure) => failure switch
    {
        OriginConnectionFailure.NotAllowed => Failed(HttpStatus.Forbidden, "http_request_denied"),
        OriginConnectionFailure.HostNotFound => Failed(BadGateway, "destination_not_found"),
        OriginConnectionFailure.Unreachable => Failed(BadGateway, "destination_ip_unroutable"),
        OriginConnectionFailure.TimedOut => Failed(GatewayTimeout, "connection_timeout"),
        OriginConnectionFailure.TlsHandshakeFailed => Failed(BadGateway, "tls_protocol_error"),
        _ => Failed(BadGateway, "connection_refused"),
    };

    private static ObliviousDohProxyResult Failed(HttpStatus status, string error)
    {
        var text = status.Code switch
        {
            403 => "forbidden",
            504 => "gateway timeout",
            _ => "bad gateway",
        };

        return new ObliviousDohProxyResult(status, "text/plain", Encoding.ASCII.GetBytes(text), "surl; error=" + error);
    }
}
