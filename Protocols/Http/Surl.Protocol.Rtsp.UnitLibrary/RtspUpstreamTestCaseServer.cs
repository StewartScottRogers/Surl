using Surl.HttpMessage;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Rtsp;

/// <summary>
/// The RTSP server half of an upstream curl test case (ADR-0080 decision 2): it reads each
/// request with Surl's own RTSP head reader, reads the body its <c>Content-Length</c> declares,
/// and answers it with the case's reply part verbatim, as
/// <see cref="RtspUpstreamTestCaseReplies"/> chooses it, keeping the connection open for the next
/// request unless the part is empty or contains <c>swsclose</c>, as upstream's <c>rtspd.c</c> does.
/// </summary>
/// <remarks>
/// <para>
/// A request whose head cannot be read ends the connection with no bytes, and so does one whose
/// reply part the case does not have. The frames of the case's <c>rtp:</c> server commands follow
/// the reply of their part.
/// </para>
/// <para>
/// Never composed by the shipped <c>surl</c>: <c>Surl.Conformance.UpstreamTestCases.UnitTests</c>
/// composes it on the loopback listener for upstream's test cases.
/// </para>
/// </remarks>
/// <param name="replies">The case's reply and record of received bytes.</param>
public sealed class RtspUpstreamTestCaseServer(RtspUpstreamTestCaseReplies replies) : IConnectionProtocolServer
{
    private readonly RtspUpstreamTestCaseReplies replies = replies ?? throw new ArgumentNullException(nameof(replies));

    /// <summary>
    /// The one scheme answered: <c>rtsp</c>.
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["rtsp"]);

    /// <summary>
    /// Answers every request on <paramref name="connection"/> with the case's reply, recording
    /// every byte read, until the client closes it or the case closes it.
    /// </summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        var recording = new RtspUpstreamTestCaseRecordingConnection(connection, replies);
        var reader = new HttpConnectionReader(recording, context.Limits.MaxRequestHeadBytes, HttpMessageProtocol.Rtsp10);
        var isFirstHead = true;
        var keepsConnectionOpen = true;
        while (keepsConnectionOpen)
        {
            var result = await reader.ReadNextRequestHeadAsync(context, isFirstHead);
            isFirstHead = false;
            keepsConnectionOpen = result.Head is { } head
                ? await AnswerAsync(head, recording, reader, context)
                : NoteNoHead(result.Outcome, context);
        }
    }

    private static bool NoteNoHead(HttpRequestHeadReadOutcome outcome, ExchangeContext context)
    {
        context.Log.Note($"No request head was read: {outcome}; closed with no bytes.");

        return false;
    }

    // False when the connection ends after this request.
    private async Task<bool> AnswerAsync(HttpRequestHead head, IConnection connection, HttpConnectionReader reader, ExchangeContext context)
    {
        await ReadBodyAsync(HttpRequestBodyFraming.Of(head).ContentLength, reader, context.CancellationToken);

        var (bytes, rtpFrames) = replies.ChooseReply(head);
        var reply = bytes ?? [];
        await connection.WriteAsync(reply, context.CancellationToken);
        await connection.WriteAsync(rtpFrames, context.CancellationToken);
        var closes = reply.Length == 0 || RtspUpstreamTestCaseReplies.Contains(reply, "swsclose");
        if (closes)
        {
            context.Log.Note($"{head.Method} {head.RequestTarget}: the case closes the connection.");
            await connection.CompleteWritesAsync(context.CancellationToken);
        }

        return !closes;
    }

    // Reads the declared count, or as much of it as the client sends before it half-closes.
    private static async Task ReadBodyAsync(long count, HttpConnectionReader reader, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var left = count;
        while (left > 0)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(0, (int)Math.Min(left, buffer.Length)), cancellationToken);
            left = read == 0 ? 0 : left - read;
        }
    }
}
