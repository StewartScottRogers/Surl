namespace Surl.Extended.Protocol.SignalR;

/// <summary>
/// Ends a Server-Sent Events response whose end was given up - at its write deadline, or at the shutdown
/// that cut a farewell short - thrown out of the <c>HttpAnswerBody.Streamed</c> producer so that no last
/// chunk is written over a stalled write. <see cref="SignalRProtocolServer"/> catches it and returns, so
/// the connection is closed, never aborted (ADR-0006, section 5 and amendment 3).
/// </summary>
internal sealed class SignalREventStreamAbandonedException()
    : Exception("The event stream's end was given up unwritten.");
