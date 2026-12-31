using Surl.Protocol.Abstractions;

namespace Surl.Core;

// The PROXY protocol header of each accepted connection (ADR-0239).
public sealed partial class ServingEngine
{
    /// <summary>
    /// Whether every accepted connection must begin with a PROXY protocol header, version 1 or 2 (ADR-0239);
    /// false by default. The header is read before the exchange opens, before an implicit TLS handshake and
    /// before the server, within the head timeout on a clock of its own started at admission. The exchange
    /// then knows the client the header claims - whatever the peer said, so a label and never proof - while
    /// the connection limits and refusals use the real peer. A missing, malformed or late header aborts the
    /// connection with nothing sent and no exchange, and publishes a <see cref="PeerRefusedEvent"/>.
    /// Datagram listeners read none.
    /// </summary>
    /// <remarks>
    /// A passive data connection must begin with a header too, read before data TLS within its accept's
    /// timeout; a missing, malformed or late one aborts it and fails the accept. Its claim is noted and used
    /// for nothing. An active data connection, which the server dials, has none. A server that checks where a
    /// data connection comes from or goes to uses <see cref="ExchangeContext.TransportRemoteEndPoint"/>.
    /// </remarks>
    public bool ReadsProxyProtocolHeader { get; init; }

    // Serves the accepted connection, first reading its header when the setting asks for one; a connection
    // without a good header never becomes an exchange.
    private async Task ReadHeaderThenServeAsync(
        IConnection connection, AcceptedConnectionRoute route, ExchangeDeadlines deadlines)
    {
        if (!ReadsProxyProtocolHeader)
        {
            await ServeAndLogExchangeAsync(connection, route, deadlines);
            return;
        }

        var proxied = new ProxyProtocolConnection(connection);

        if (await ReadProxyProtocolHeaderAsync(proxied, route, deadlines))
        {
            await ServeAndLogExchangeAsync(proxied, route, deadlines);
        }
    }

    // True when the connection holds a good header. Otherwise the connection was refused and aborted, or
    // the idle timeout, the maximum duration or shutdown ended it first, which leaves it to close gracefully.
    private async Task<bool> ReadProxyProtocolHeaderAsync(
        ProxyProtocolConnection connection, AcceptedConnectionRoute route, ExchangeDeadlines deadlines)
    {
        var peer = connection.TransportRemoteEndPoint;
        using var headTimeout = new CancellationTokenSource(exchangeLimits.HeadTimeout, timeProvider);
        using var headTimeoutOrExchangeEnd = CancellationTokenSource.CreateLinkedTokenSource(headTimeout.Token, deadlines.Token);
        string? refusal;

        try
        {
            var reading = await ProxyProtocolHeaderReader.ReadAsync(
                new IdleClockRestartingConnection(connection, deadlines), headTimeoutOrExchangeEnd.Token);
            connection.Header = reading.Header;
            refusal = reading.RefusalReason;
        }
        catch (IOException failure)
        {
            // A reset is a close: before any byte the header is missing, after one it is cut off.
            NoteOutsideExchange($"Reading the PROXY protocol header from {peer} failed: {LoggedFailure.Describe(failure)}");
            refusal = connection.HasReceivedBytes
                ? ProxyProtocolHeaderReading.MalformedReason
                : ProxyProtocolHeaderReading.MissingReason;
        }
        catch (OperationCanceledException) when (!deadlines.Token.IsCancellationRequested)
        {
            refusal = ProxyProtocolHeaderReading.TimedOutReason;
        }
        catch (OperationCanceledException)
        {
            NoteOutsideExchange(
                $"Closed a connection from {peer} on {ReportedListenUrl.Format(route.ListenUrl)} before its PROXY protocol header was complete: {deadlines.Reason}.");
            return false;
        }

        if (refusal is null)
        {
            return true;
        }

        PublishPeerRefused(route.ListenUrl, peer, refusal);
        connection.Abort();

        return false;
    }
}
