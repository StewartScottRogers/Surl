using System.Globalization;

namespace Surl.Quic;

/// <summary>Why a connection's handshake failed, for the operator's log only.</summary>
internal static class QuicHandshakeFailureReason
{
    /// <summary>
    /// The reason, or null when the handshake did not fail: it completed, or nothing has ended the
    /// connection.
    /// </summary>
    /// <param name="connection">The connection, before it is disposed.</param>
    /// <param name="handshakeTimeout">The <see cref="QuicServerConnectionOptions.HandshakeTimeout"/> it was given, the servers' head timeout.</param>
    public static string? Of(QuicServerConnection connection, TimeSpan? handshakeTimeout)
    {
        if (connection.IsHandshakeComplete)
        {
            return null;
        }

        if (connection.ViolationClose is { } violation)
        {
            return QuicCloseNote.DescribeViolation(violation);
        }

        if (connection.ClientClose is { } close)
        {
            return QuicCloseNote.DescribeClientHandshakeClose(close);
        }

        if (connection.IsHandshakeTimedOut)
        {
            return string.Create(CultureInfo.InvariantCulture, $"no handshake within the head timeout of {handshakeTimeout!.Value.TotalSeconds} s");
        }

        return connection.IsDiscardedForIdleTimeout
            ? "no handshake within the QUIC idle timeout; the connection was discarded without a close"
            : null;
    }
}
