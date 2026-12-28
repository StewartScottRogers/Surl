using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using Surl.Protocol.Abstractions;

namespace Surl.Quic;

/// <summary>
/// Serves one QUIC connection over one <see cref="IDatagramFlow"/> (ADR-0086 decision 4): it feeds
/// the flow's datagrams to a <see cref="QuicServerConnection"/>, sends what the connection returns,
/// acts on the connection's deadlines on the injected <see cref="TimeProvider"/>, and, once the
/// handshake is complete, hands the connection to an <see cref="IQuicApplicationProtocol"/>.
/// </summary>
/// <remarks>
/// The ALPN protocols agreed and the transport parameters sent are the
/// <see cref="QuicServerConnectionOptions"/>' own, so HTTP/3 and DNS over QUIC both ride this loop.
/// </remarks>
public sealed class QuicDatagramFlowServer
{
    private readonly QuicServerConnectionOptions options;
    private readonly IQuicApplicationProtocol applicationProtocol;
    private readonly TimeProvider timeProvider;
    private readonly RandomNumberGenerator random;

    /// <summary>Creates a server that hands each connection to <paramref name="applicationProtocol"/>.</summary>
    /// <param name="options">What each connection serves: certificate, ALPN protocols, timeouts and transport parameters.</param>
    /// <param name="applicationProtocol">The protocol each connection is handed to once its handshake is complete.</param>
    /// <param name="timeProvider">The clock the connection's deadlines are measured and waited for on.</param>
    /// <param name="random">The source of the server's connection IDs and TLS randomness.</param>
    public QuicDatagramFlowServer(
        QuicServerConnectionOptions options,
        IQuicApplicationProtocol applicationProtocol,
        TimeProvider timeProvider,
        RandomNumberGenerator random)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(applicationProtocol);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(random);
        this.options = options;
        this.applicationProtocol = applicationProtocol;
        this.timeProvider = timeProvider;
        this.random = random;
    }

    /// <summary>
    /// Serves the connection <paramref name="flow"/>'s first datagram starts, until it ends: closed
    /// by either side, discarded at the idle timeout, or by the application returning (which closes
    /// it with application error code 0). A connection closed by either side is held in its closing
    /// or draining state (RFC 9000 section 10.2) until that state ends on the clock; the application
    /// is told the connection ended as soon as it closes.
    /// </summary>
    /// <param name="flow">The client's datagrams, starting with its first Initial.</param>
    /// <param name="cancellationToken">Stops serving at once, in the closing or draining state too; the application's token is cancelled with it.</param>
    /// <param name="closingEndToken">Once cancelled, ends a flow whose connection has closed (closing or draining state) at once; does nothing to a connection still open, which is closed first as ever (ADR-0196).</param>
    /// <returns>A task that completes when the connection has ended and the application has returned; an exception the application threw is thrown from it.</returns>
    /// <exception cref="TlsHandshakeException">
    /// The connection ended with its handshake unfinished: a rule of QUIC or TLS was broken, the client
    /// closed it, or nothing finished it in time. <see cref="TlsHandshakeException.OperatorReason"/> says which.
    /// </exception>
    public Task ServeAsync(IDatagramFlow flow, CancellationToken cancellationToken, CancellationToken closingEndToken = default)
    {
        ArgumentNullException.ThrowIfNull(flow);
        return ServeFlowAsync(flow, cancellationToken, closingEndToken);
    }

    /// <summary>Runs the loop, then always ends the application's side and waits for it, and only then throws what the loop threw.</summary>
    private async Task ServeFlowAsync(IDatagramFlow flow, CancellationToken cancellationToken, CancellationToken closingEndToken)
    {
        var connection = new QuicServerConnection(options, timeProvider, random);
        // Not linked to cancellationToken: Ended is cancelled only once the application's side has
        // ended, so a call the application makes on seeing it is always refused.
        var ending = new CancellationTokenSource();
        var loop = new QuicDatagramFlowLoop(
            new QuicApplicationConnection(connection, flow, ending), flow, applicationProtocol, timeProvider, closingEndToken);
        ExceptionDispatchInfo? loopFailure = null;
        try
        {
            await loop.RunAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            loopFailure = ExceptionDispatchInfo.Capture(exception);
        }

        await loop.EndAsync();
        ending.Dispose();
        var handshakeFailure = QuicHandshakeFailureReason.Of(connection, options.HandshakeTimeout);
        connection.Dispose();
        ThrowHowServingFailed(handshakeFailure, loopFailure);
    }

    // A failed handshake is the client's failing, noted by the engine as one over TCP is; a flow or
    // server fault under it stays the fault. Cancelling a connection already failed changes nothing.
    private static void ThrowHowServingFailed(string? handshakeFailure, ExceptionDispatchInfo? loopFailure)
    {
        var cause = loopFailure?.SourceException;
        if (handshakeFailure is not null && cause is null or OperationCanceledException)
        {
            throw new TlsHandshakeException("The TLS handshake failed.", cause, handshakeFailure);
        }

        loopFailure?.Throw();
    }
}
