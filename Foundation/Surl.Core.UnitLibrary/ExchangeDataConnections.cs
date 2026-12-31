using System.Net;
using Surl.Protocol.Abstractions;

namespace Surl.Core;

/// <summary>
/// One exchange's <see cref="ExchangeContext.DataConnections"/> (ADR-0052, decision 9): opens
/// data connections through the engine's opener and hands each out wrapped like the control
/// connection, so its bytes restart the exchange's idle clock and reach the exchange's log, with
/// a note when it opens and closes. Disposing it at the exchange's end disposes every listener
/// and data connection the server left open.
/// </summary>
/// <remarks>
/// A data connection is part of its exchange: it is not counted against the connection limits
/// and gets no exchange ID of its own.
/// </remarks>
/// <param name="opener">The engine's opener, which makes the transports.</param>
/// <param name="log">The exchange's log.</param>
/// <param name="deadlines">The exchange's clocks.</param>
internal sealed class ExchangeDataConnections(IDataConnectionOpener opener, IExchangeLog log, ExchangeDeadlines deadlines)
    : IDataConnectionOpener, IAsyncDisposable
{
    private readonly Lock gate = new();
    private readonly HashSet<IAsyncDisposable> stillOpen = [];

    /// <inheritdoc/>
    public async ValueTask<IPassiveDataListener> StartPassiveListenerAsync(
        EndPoint controlLocal, EndPoint controlRemote, CancellationToken cancellationToken)
    {
        var listener = await opener.StartPassiveListenerAsync(controlLocal, controlRemote, cancellationToken);

        return Track(new ExchangePassiveDataListener(listener, this));
    }

    /// <inheritdoc/>
    public async ValueTask<IConnection> ConnectActiveAsync(
        EndPoint controlRemote, IPEndPoint target, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var connection = await opener.ConnectActiveAsync(controlRemote, target, timeout, cancellationToken);

        return Opened(connection, "active to");
    }

    /// <summary>
    /// Disposes every listener and data connection still open, even after one fails to dispose.
    /// </summary>
    /// <returns>A task that completes once every one has been disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        IAsyncDisposable[] leftOpen;

        lock (gate)
        {
            leftOpen = [.. stillOpen];
        }

        foreach (var disposable in leftOpen)
        {
            try
            {
                await disposable.DisposeAsync();
            }
            catch (Exception)
            {
            }
        }
    }

    /// <summary>
    /// Notes that <paramref name="connection"/> opened and hands it out wrapped.
    /// </summary>
    /// <param name="connection">The data connection the opener or a listener handed out.</param>
    /// <param name="direction">How it opened: <c>passive from</c> or <c>active to</c>.</param>
    /// <returns>The wrapped connection.</returns>
    internal IConnection Opened(IConnection connection, string direction)
    {
        connection.EndLingeringCloseWhenCancelled(LingeringCloseEnd);
        log.Note($"Data connection opened: {direction} {connection.RemoteEndPoint}.");

        IConnection opened = new IdleClockRestartingConnection(new RecordingConnection(connection, log), deadlines);

        if (DropBudget is { } budget)
        {
            opened = new DroppingAfterBytesConnection(opened, budget);
        }

        return Track(new ExchangeDataConnection(opened, log, this));
    }

    /// <summary>
    /// Gets the clock a passive data connection's PROXY protocol header is timed on (ADR-0239), or
    /// <see langword="null"/>, the default, when none is read.
    /// </summary>
    internal TimeProvider? ProxyProtocolHeaderClock { get; init; }

    /// <summary>
    /// Reads the PROXY protocol header an accepted passive connection must begin with, and notes it; the
    /// address it claims is used for nothing. A missing, malformed or late header aborts and disposes the
    /// connection.
    /// </summary>
    /// <param name="connection">The connection as the listener accepted it.</param>
    /// <param name="timeoutToken">Cancelled when the header is late.</param>
    /// <param name="cancellationToken">Cancelled when the exchange is given up on.</param>
    /// <returns>A task that completes once the header has been consumed, and no byte after it.</returns>
    /// <exception cref="DataConnectionException">The header was refused.</exception>
    internal async ValueTask ReadProxyProtocolHeaderAsync(
        IConnection connection, CancellationToken timeoutToken, CancellationToken cancellationToken)
    {
        connection.EndLingeringCloseWhenCancelled(LingeringCloseEnd);
        var proxied = new ProxyProtocolConnection(connection);

        if (await ReadHeaderRefusalAsync(proxied, timeoutToken, cancellationToken) is not { } refusal)
        {
            log.Note(proxied.DescribeHeader());
            return;
        }

        // Refused or cancelled: nothing else holds the connection yet, so it is closed here. A cancelled
        // exchange's is closed gracefully, as its control connection is.
        if (!cancellationToken.IsCancellationRequested)
        {
            log.Note($"Closed the data connection from {connection.RemoteEndPoint}: {refusal}.");
            connection.Abort();
        }

        await DisposeQuietlyAsync(connection);
        cancellationToken.ThrowIfCancellationRequested();

        throw new DataConnectionException(
            refusal == ProxyProtocolHeaderReading.TimedOutReason ? DataConnectionFailure.TimedOut : DataConnectionFailure.Refused,
            $"The data connection's PROXY protocol header was refused: {refusal}.");
    }

    // Null when the connection holds a good header, which is then set on it; otherwise why it is refused. A read
    // cancelled with the exchange reads as late here, and the caller tells them apart.
    private async ValueTask<string?> ReadHeaderRefusalAsync(
        ProxyProtocolConnection connection, CancellationToken timeoutToken, CancellationToken cancellationToken)
    {
        using var timeoutOrExchangeEnd = CancellationTokenSource.CreateLinkedTokenSource(timeoutToken, cancellationToken);

        try
        {
            var reading = await ProxyProtocolHeaderReader.ReadAsync(
                new IdleClockRestartingConnection(connection, deadlines), timeoutOrExchangeEnd.Token);
            connection.Header = reading.Header;

            return reading.RefusalReason;
        }
        catch (IOException failure)
        {
            // A reset is a close: before any byte the header is missing, after one it is cut off.
            log.Note($"Reading the PROXY protocol header failed: {LoggedFailure.Describe(failure)}");

            return connection.HasReceivedBytes
                ? ProxyProtocolHeaderReading.MalformedReason
                : ProxyProtocolHeaderReading.MissingReason;
        }
        catch (OperationCanceledException)
        {
            return ProxyProtocolHeaderReading.TimedOutReason;
        }
    }

    // A connection that fails to dispose does not change why it was given up.
    private static async ValueTask DisposeQuietlyAsync(IConnection connection)
    {
        try
        {
            await connection.DisposeAsync();
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Gets or sets the count an <c>Accept</c>-stage drop rule with after-bytes shares across the
    /// exchange's connections (ADR-0124 amendment, BL-1518); every data connection opened after it
    /// is set joins it. <see langword="null"/> when no such rule applies.
    /// </summary>
    internal ExchangeDropBudget? DropBudget { get; set; }

    /// <summary>
    /// Gets the token that ends the lingering close of every data connection opened, as it ends the
    /// control connection's (ADR-0237).
    /// </summary>
    internal CancellationToken LingeringCloseEnd { get; init; }

    /// <summary>
    /// Stops tracking <paramref name="disposable"/>, which has been disposed.
    /// </summary>
    /// <param name="disposable">The listener or data connection.</param>
    internal void Forget(IAsyncDisposable disposable)
    {
        lock (gate)
        {
            stillOpen.Remove(disposable);
        }
    }

    private T Track<T>(T disposable)
        where T : IAsyncDisposable
    {
        lock (gate)
        {
            stillOpen.Add(disposable);
        }

        return disposable;
    }
}
