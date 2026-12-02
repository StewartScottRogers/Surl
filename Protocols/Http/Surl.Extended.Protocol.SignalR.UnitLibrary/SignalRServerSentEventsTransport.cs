using System.Text;
using Surl.HttpServing;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// The Server-Sent Events transport: each record the hub sends is one event's <c>data</c> on the open
/// response, and the client's half arrives by HTTP Post (TransportProtocols.md "Server-Sent Events"; ADR-0119,
/// decision 2, amendment 1). It carries the Text transfer format only. It applies the end's write deadline
/// (ADR-0006 section 5 and amendment 3) to the work queued ahead of the end and to the hub Close. The
/// response's last chunk and the completion of writes, which the HTTP writer sends after an end completed in
/// time, with or without a hub Close, are not this class's: for a limit's end the answer gives the writer
/// <see cref="SignalRHubSession.LimitEndWriteDueAt"/>, the same deadline, to end the response by.
/// </summary>
/// <param name="posts">The client's posted payloads.</param>
/// <param name="writer">Writes a piece of the open response.</param>
/// <param name="context">The exchange: its log and shutdown.</param>
internal sealed class SignalRServerSentEventsTransport(SignalRPostedPayloads posts, HttpAnswerChunkWriter writer, ExchangeContext context) : ISignalRHubTransport
{
    private static readonly string LimitMissedNote =
        $"The event stream's end was not written within the limit's {SignalRHubSession.EndWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without waiting for it.";

    /// <inheritdoc/>
    public SemaphoreSlim WriteGate { get; } = new(1, 1);

    /// <inheritdoc/>
    public bool CarriesBinary => false;

    /// <inheritdoc/>
    public bool AppliesEndWriteDeadline => true;

    /// <summary>
    /// Whether the connection's end was given up at its write deadline, or at the shutdown that cut a
    /// farewell short. A stalled write may then still be in progress, so nothing more may be written to
    /// the response, its last chunk included.
    /// </summary>
    public bool MissedEndWriteDeadline { get; private set; }

    /// <summary>
    /// One record as an event: each of its lines is a <c>data</c> field, and a blank line ends the event
    /// (the HTML Standard's "Server-sent events"; TransportProtocols.md "Server-Sent Events").
    /// </summary>
    /// <param name="record">The record's bytes.</param>
    /// <returns>The event's bytes.</returns>
    public static byte[] Event(byte[] record)
    {
        var text = new StringBuilder();
        foreach (var line in Encoding.UTF8.GetString(record).Split('\n'))
        {
            text.Append("data: ").Append(line.TrimEnd('\r')).Append("\r\n");
        }

        return Encoding.UTF8.GetBytes(text.Append("\r\n").ToString());
    }

    /// <inheritdoc/>
    public void Dispose() => WriteGate.Dispose();

    /// <inheritdoc/>
    public Task<SignalRTransportRead> ReadAsync(CancellationToken token) => posts.ReadAsync(token);

    /// <inheritdoc/>
    public async Task<bool> TryWriteRecordAsync(byte[] record, bool isBinary, CancellationToken token)
    {
        await writer(Event(record), token);

        return true;
    }

    /// <inheritdoc/>
    public async Task WriteEndAsync(SignalRSessionEnd end, byte[]? hubClose, bool isBinary, CancellationToken endDeadline, CancellationToken token)
    {
        posts.Close(end);
        using var cutOff = CancellationTokenSource.CreateLinkedTokenSource(endDeadline, AlsoCutsOff(end, token));
        if (await TryWriteHubCloseAsync(hubClose, cutOff.Token))
        {
            return;
        }

        if (!end.IsFarewell)
        {
            token.ThrowIfCancellationRequested();
        }

        MissedEndWriteDeadline = true;
        context.Log.Note(end.IsFarewell ? SignalRHubSession.FarewellMissedNote : LimitMissedNote);
    }

    // What cuts an end off besides its deadline: the exchange's token, except for the farewell, whose
    // exchange is already cancelled and which shutdown cuts short when a limit cancelled the exchange
    // (ADR-0119, amendment 2).
    private CancellationToken AlsoCutsOff(SignalRSessionEnd end, CancellationToken token)
    {
        if (!end.IsFarewell)
        {
            return token;
        }

        return context.ShutdownToken.IsCancellationRequested ? CancellationToken.None : context.ShutdownToken;
    }

    // False when cutOff stopped the writing first; nothing is written when it already has, since a write the
    // session left behind may still be in progress. The wait is cut off as well as the write, which may not
    // heed its token.
    private async Task<bool> TryWriteHubCloseAsync(byte[]? hubClose, CancellationToken cutOff)
    {
        if (cutOff.IsCancellationRequested)
        {
            return false;
        }

        if (hubClose is null)
        {
            return true;
        }

        try
        {
            await writer(Event(hubClose), cutOff).AsTask().WaitAsync(cutOff);

            return true;
        }
        catch (OperationCanceledException) when (cutOff.IsCancellationRequested)
        {
            return false;
        }
    }
}
