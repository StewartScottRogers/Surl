using System.Globalization;
using System.Text;
using Surl.Quic;
using Surl.Tls13;

namespace Surl.Http3;

/// <summary>
/// The exchange log's note of the server's own <c>CONNECTION_CLOSE</c> for a client that broke a
/// rule of QUIC or TLS: the error code, the TLS alert if it was one, and what was wrong.
/// </summary>
internal static class Http3ViolationCloseNote
{
    /// <summary>The note of a close with <paramref name="errorCode"/>.</summary>
    /// <param name="errorCode">The transport error code sent.</param>
    /// <param name="alert">The TLS alert, or null for a QUIC rule.</param>
    /// <param name="reason">What was wrong; it is escaped as a client's own reason phrase is (ADR-0006 section 3).</param>
    /// <returns>The note.</returns>
    public static string Describe(ulong errorCode, TlsAlert? alert, string reason)
    {
        var code = "0x" + errorCode.ToString("x", CultureInfo.InvariantCulture);
        var fault = alert is { } value
            ? $"on the TLS alert {value} ({((byte)value).ToString(CultureInfo.InvariantCulture)}), transport error {code}"
            : $"with transport error {code} ({(QuicTransportErrorCode)errorCode})";
        var shown = string.Concat(Encoding.UTF8.GetBytes(reason).Select(Http3ClientCloseNote.RenderByte));
        return $"surl closed the QUIC connection {fault}: {shown}";
    }
}
