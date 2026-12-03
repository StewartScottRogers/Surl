using System.Globalization;
using Surl.Protocol.Abstractions;
using Surl.Qpack;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// Serves one HTTP/3 request stream (RFC 9114 section 4; ADR-0082 decisions 7 and 9): reads its
/// <c>HEADERS</c>, maps the request with <see cref="Http3RequestHeadMapping"/>, and hands it to the
/// <see cref="IHttp3RequestStreamHandler"/> as an <see cref="Http3RequestStream"/>.
/// </summary>
/// <remarks>
/// <para>
/// The head timeout runs from the stream's first byte: a <c>HEADERS</c> not whole within it, or a
/// stream that ends before one, is reset and stopped <c>H3_REQUEST_INCOMPLETE</c>. Unknown frame
/// types before it are skipped; <c>DATA</c> before it, and any frame not allowed on a request
/// stream, is <c>H3_FRAME_UNEXPECTED</c>. A <c>HEADERS</c> longer than <c>--max-message</c>, or that
/// decodes to a larger section, is answered <c>:status 431</c> with <c>FIN</c> and then
/// <c>STOP_SENDING</c> <c>H3_NO_ERROR</c>, without reading it; a section QPACK cannot decode is
/// <c>QPACK_DECOMPRESSION_FAILED</c>. A malformed request is reset and stopped <c>H3_MESSAGE_ERROR</c>.
/// </para>
/// <para>
/// A handler that returns with the request's body still arriving - a refusal, or a <c>413</c> past
/// the upload limit - is followed by <c>STOP_SENDING</c> <c>H3_NO_ERROR</c> (RFC 9114 section 4.1),
/// unless it already stopped the stream. Connection errors are thrown as
/// <see cref="Http3ConnectionException"/> for the connection to close with.
/// </para>
/// <para>
/// A handler that throws ends its own stream only (ADR-0198, decision 4): an answer not ended is
/// reset <c>H3_INTERNAL_ERROR</c>, with <c>STOP_SENDING</c> the same while the request is still
/// arriving; after an ended one a request still arriving only gets <c>STOP_SENDING</c>
/// <c>H3_NO_ERROR</c>; and nothing is sent once the connection has ended or the streams are cut off.
/// The exchange log gets
/// <c>Exchange &lt;id&gt; reset a stream because the protocol server threw &lt;Type&gt;: &lt;Message&gt; (stream &lt;n&gt;)</c>,
/// or, when no <c>H3_INTERNAL_ERROR</c> follows,
/// <c>Exchange &lt;id&gt; sent no INTERNAL_ERROR although the protocol server threw ...</c>.
/// A connection error, the cancellation of a cut-off stream, a stream the client reset and a write
/// the client stopped with <c>STOP_SENDING</c> are not such a throw.
/// </para>
/// <para>
/// With extended <c>CONNECT</c> handlers registered (ADR-0086 decision 3), a request carrying
/// <c>:protocol</c> goes to the handler for that protocol as an
/// <see cref="Http3ExtendedConnectSession"/>, or, when none is registered for it, is answered
/// <c>:status 501</c> with <c>FIN</c> and then <c>STOP_SENDING</c> <c>H3_NO_ERROR</c> (RFC 9220
/// section 3: "SHOULD respond ... with a 501 (Not Implemented)"). A stream whose first integer is a
/// registered bidirectional stream signal is read as that signal and a session ID and handed over
/// as an <see cref="Http3SessionStream"/>; the signal anywhere later on a request stream is
/// <c>H3_FRAME_ERROR</c>.
/// </para>
/// </remarks>
/// <param name="connection">The connection.</param>
/// <param name="reader">The request stream.</param>
/// <param name="handler">Serves each well-formed request.</param>
/// <param name="options">The server's options.</param>
/// <param name="context">The exchange: its clock, limits and log.</param>
/// <param name="fieldSections">The connection's QPACK.</param>
/// <param name="extendedConnect">The connection's extended <c>CONNECT</c> registrations and sessions.</param>
internal sealed class Http3RequestStreamServer(
    QuicApplicationConnection connection,
    Http3StreamReader reader,
    IHttp3RequestStreamHandler handler,
    Http3ServerOptions options,
    ExchangeContext context,
    Http3FieldSections fieldSections,
    Http3ExtendedConnect extendedConnect)
{
    private readonly Http3FrameLimit frameLimit = new(context.Limits.MaxMessageBytes);

    private Http3RequestStream? requestStream;
    private Http3SessionStream? claimedStream;

    private QuicStream Stream => reader.Stream;

    // The answer is over once the handler ended or reset it, or the client's STOP_SENDING did.
    private bool HasEndedAnswer =>
        requestStream?.HasEndedAnswer == true || claimedStream?.HasEndedAnswer == true || Stream.StopSendingErrorCode is not null;

    private bool IsRequestStillArriving => requestStream is { } request
        ? request.IsRequestBodyStillArriving && !request.HasStoppedRequest
        : !Stream.IsReadComplete && claimedStream?.HasStoppedRequest != true;

    /// <summary>Serves the stream until it is answered, refused or abandoned.</summary>
    /// <param name="cancellationToken">Cancelled when the connection ends, fails or shuts down.</param>
    /// <returns>A task that completes when the stream is done.</returns>
    /// <exception cref="Http3ConnectionException">The client broke a rule that ends the connection.</exception>
    public async Task ServeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ServeRequestAsync(cancellationToken);
        }
        catch (Http3StreamAbandonedException abandoned)
        {
            context.Log.Note(abandoned.Message);
        }
        catch (InvalidOperationException stopped) when (Stream.StopSendingErrorCode is not null)
        {
            context.Log.Note($"The client stopped stream {Stream.Id} with STOP_SENDING 0x{Stream.StopSendingErrorCode:x} before its answer was sent: {stopped.Message}");
        }
        catch (OperationCanceledException refused) when (refused.CancellationToken == connection.Ended)
        {
            // A call the closing connection refused, perhaps before Ended is cancelled: the stream went with it.
        }
        catch (Exception thrown) when (IsStreamFault(thrown, cancellationToken))
        {
            await EndFailedStreamAsync(thrown, cancellationToken);
        }
        finally
        {
            extendedConnect.Decide(Stream.Id);
        }
    }

    private async Task ServeRequestAsync(CancellationToken cancellationToken)
    {
        if (await ReadHeadWithinTimeoutAsync(cancellationToken) is not { } section)
        {
            return;
        }

        var decoded = fieldSections.Decode(Stream.Id, section);
        if (decoded.Error == QpackDecodingError.FieldSectionTooLarge)
        {
            await AnswerFieldSectionTooLargeAsync($"its field section decodes past the {context.Limits.MaxMessageBytes}-byte message limit", cancellationToken);
            return;
        }

        if (!decoded.IsDecoded)
        {
            throw new Http3ConnectionException(Http3ErrorCode.QpackDecompressionFailed, $"the field section of stream {Stream.Id} could not be decoded: {decoded.Error}");
        }

        context.DecryptedBytes.Received(ExchangeBytesLayer.Decoded, (long)Stream.Id, Http3DecodedHeaderText.Bytes(decoded.FieldLines));
        var (head, malformation) = Http3RequestHeadMapping.Map(decoded.FieldLines, extendedConnect.IsEnabled);
        if (head is null)
        {
            await AbortAsync(Http3ErrorCode.MessageError, $"the request is malformed: {malformation}", cancellationToken);
            return;
        }

        await HandAsync(head, cancellationToken);
    }

    // Null when the stream was refused or abandoned before a whole HEADERS frame arrived.
    private async Task<byte[]?> ReadHeadWithinTimeoutAsync(CancellationToken cancellationToken)
    {
        if (!await reader.HasMoreBeforeFinAsync(cancellationToken))
        {
            await AbortAsync(Http3ErrorCode.RequestIncomplete, "it ended before any frame", cancellationToken);
            return null;
        }

        using var headTimeout = new CancellationTokenSource(Http3HeadTimeoutDelay.For(context.Limits.HeadTimeout), context.TimeProvider);
        using var headTimeoutOrConnection = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, headTimeout.Token);
        try
        {
            return await ReadHeadersFrameAsync(headTimeoutOrConnection.Token, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await AbortAsync(Http3ErrorCode.RequestIncomplete, "its HEADERS was not whole within the head timeout", cancellationToken);
            return null;
        }
    }

    private async Task<byte[]?> ReadHeadersFrameAsync(CancellationToken readToken, CancellationToken cancellationToken)
    {
        var isFirst = true;
        while (await reader.ReadIntegerOrEndAsync(readToken) is { } type)
        {
            if (extendedConnect.HandlerForSignal(type) is { } claimant)
            {
                await ClaimAsync(claimant, type, isFirst, readToken, cancellationToken);
                return null;
            }

            isFirst = false;
            var header = new Http3FrameHeader(type, await reader.ReadIntegerAsync(readToken));
            if (header.Type == Http3FrameType.Headers)
            {
                return frameLimit.IsTooLong(header)
                    ? await AnswerHeadersTooLongAsync(header, cancellationToken)
                    : await reader.ReadExactlyAsync((int)header.Length, readToken);
            }

            if (header.Type == Http3FrameType.Data || Http3FrameType.IsUnexpectedOnRequestStream(header.Type))
            {
                throw new Http3ConnectionException(Http3ErrorCode.FrameUnexpected, $"a frame of type 0x{header.Type:x} arrived on request stream {Stream.Id} before its HEADERS");
            }

            frameLimit.Check(header, Stream.Id);
            await reader.SkipAsync(header.Length, readToken);
        }

        await AbortAsync(Http3ErrorCode.RequestIncomplete, "it ended before its HEADERS", cancellationToken);
        return null;
    }

    // A stream that opens with a registered signal belongs to a session (WebTransport's 0x41); later, the signal is malformed.
    private async Task ClaimAsync(IHttp3ExtendedConnectHandler claimant, ulong signal, bool isFirst, CancellationToken readToken, CancellationToken cancellationToken)
    {
        if (!isFirst)
        {
            throw new Http3ConnectionException(Http3ErrorCode.FrameError, $"the stream signal 0x{signal:x} arrived on request stream {Stream.Id} after its first frame");
        }

        var sessionId = await reader.ReadIntegerAsync(readToken);
        claimedStream = new Http3SessionStream(connection, reader, sessionId);
        await extendedConnect.HandOverAsync(claimant, claimedStream, cancellationToken);
    }

    private async Task<byte[]?> AnswerHeadersTooLongAsync(Http3FrameHeader header, CancellationToken cancellationToken)
    {
        await AnswerFieldSectionTooLargeAsync($"its {header.Length}-byte HEADERS is past the {frameLimit.MaxLength}-byte message limit", cancellationToken);
        return null;
    }

    // ADR-0082 decision 7: 431 with FIN, then STOP_SENDING H3_NO_ERROR; the connection carries on.
    private async Task AnswerFieldSectionTooLargeAsync(string reason, CancellationToken cancellationToken)
    {
        context.Log.Note($"Stream {Stream.Id} was answered 431 and stopped with H3_NO_ERROR: {reason}.");
        await connection.WriteAsync(Stream, Http3FrameWriter.Frame(Http3FrameType.Headers, fieldSections.Encode(FixedAnswer("431"))), true, cancellationToken);
        await connection.StopSendingAsync(Stream, (ulong)Http3ErrorCode.NoError, cancellationToken);
    }

    private async Task HandAsync(Http3RequestHead head, CancellationToken cancellationToken)
    {

        // An extended CONNECT's stream stays open for capsules, which never wait on a HasMoreAsync.
        var isAnnounced = head.Protocol is not null || head.ContentLength > 0 || head.ExpectsContinue || (head.ContentLength is null && await reader.HasMoreAsync(cancellationToken));
        var stream = new Http3RequestStream(connection, reader, fieldSections, frameLimit, extendedConnect, head, isAnnounced, context.Log, context.DecryptedBytes);
        requestStream = stream;
        await (head.Protocol is { } protocol ? ServeExtendedConnectAsync(stream, protocol, cancellationToken) : ServeOrdinaryRequestAsync(stream, cancellationToken));
        if (stream.IsRequestBodyStillArriving && !stream.HasStoppedRequest)
        {
            await stream.StopRequestAsync(Http3ErrorCode.NoError, cancellationToken);
        }
    }

    // An ordinary request is no session: the datagrams held for its stream are dropped now, not when it ends.
    private Task ServeOrdinaryRequestAsync(Http3RequestStream stream, CancellationToken cancellationToken)
    {
        extendedConnect.Decide(Stream.Id);
        return handler.ServeRequestStreamAsync(stream, cancellationToken);
    }

    private async Task ServeExtendedConnectAsync(Http3RequestStream stream, string protocol, CancellationToken cancellationToken)
    {
        if (extendedConnect.HandlerForProtocol(protocol) is { } sessionHandler)
        {
            await extendedConnect.ServeAsync(new Http3ExtendedConnectSession(connection, stream, sessionHandler, extendedConnect, frameLimit), cancellationToken);
            return;
        }

        // RFC 9220 section 3: an unknown or unsupported :protocol SHOULD be answered 501 (Not Implemented).
        context.Log.Note($"Stream {Stream.Id} was answered 501: no handler serves the extended CONNECT protocol {protocol}.");
        await stream.WriteHeadersAsync(FixedAnswer("501"), endStream: true, cancellationToken);
    }

    private QpackFieldLine[] FixedAnswer(string status) => options.ServerFieldValue is { } server
        ? [new(":status", status), new("server", server), new("content-length", "0")]
        : [new(":status", status), new("content-length", "0")];

    // A connection error closes the connection, and a cancellation of cut-off streams is their end;
    // anything else thrown is a fault of this stream alone.
    private bool IsStreamFault(Exception thrown, CancellationToken cancellationToken) =>
        thrown is not Http3ConnectionException && !(thrown is OperationCanceledException && IsCutOff(cancellationToken));

    // Whether the stream is gone already: the connection has ended, or its streams are cut off, as a
    // cancelled exchange cuts them unless a shutdown grace is still serving them (ADR-0198, amendment 2).
    internal static bool IsCutOff(QuicApplicationConnection connection, Http3ServerOptions options, ExchangeContext context, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
        || connection.Ended.IsCancellationRequested
        || (options.ShutdownGrace is null && context.CancellationToken.IsCancellationRequested);

    private bool IsCutOff(CancellationToken cancellationToken) => IsCutOff(connection, options, context, cancellationToken);

    // ADR-0198, decision 4 and amendment 1: the stream of a handler that threw is never left
    // unanswered, and the note says whether H3_INTERNAL_ERROR follows.
    private async Task EndFailedStreamAsync(Exception thrown, CancellationToken cancellationToken)
    {
        var isCutOff = IsCutOff(cancellationToken);
        var resets = !isCutOff && !HasEndedAnswer;
        var did = resets ? "reset a stream because" : "sent no INTERNAL_ERROR although";
        context.Log.Note($"Exchange {context.ExchangeId} {did} the protocol server threw {thrown.GetType().Name}: {thrown.Message} (stream {Stream.Id})");
        if (isCutOff)
        {
            return;
        }

        try
        {
            await (resets ? ResetFailedAnswerAsync(cancellationToken) : StopArrivingRequestAsync(Http3ErrorCode.NoError, cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // The connection closed or the streams were cut off under the reset: nobody is left to tell.
        }
    }

    // RFC 9114 sections 8 and 8.1: RESET_STREAM, and STOP_SENDING while the request still arrives.
    private async Task ResetFailedAnswerAsync(CancellationToken cancellationToken)
    {
        await connection.ResetAsync(Stream, (ulong)Http3ErrorCode.InternalError, cancellationToken);
        await StopArrivingRequestAsync(Http3ErrorCode.InternalError, cancellationToken);
    }

    private async Task StopArrivingRequestAsync(Http3ErrorCode code, CancellationToken cancellationToken)
    {
        if (IsRequestStillArriving)
        {
            await connection.StopSendingAsync(Stream, (ulong)code, cancellationToken);
        }
    }

    // A stream error (RFC 9114 section 8): the answer side is reset and the client asked to stop.
    private async Task AbortAsync(Http3ErrorCode code, string reason, CancellationToken cancellationToken)
    {
        context.Log.Note($"Stream {Stream.Id} was reset with {code}: {reason}.");
        await connection.ResetAsync(Stream, (ulong)code, cancellationToken);
        await connection.StopSendingAsync(Stream, (ulong)code, cancellationToken);
    }
}
