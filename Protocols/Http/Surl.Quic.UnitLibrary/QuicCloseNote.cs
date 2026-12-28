using System.Globalization;
using System.Text;
using Surl.Tls13;

namespace Surl.Quic;

/// <summary>
/// The words of the operator's log about a QUIC <c>CONNECTION_CLOSE</c>, for the servers that
/// run on QUIC. Text a peer chose is escaped (ADR-0006 section 3).
/// </summary>
public static class QuicCloseNote
{
    /// <summary>The most bytes of a reason phrase <see cref="DescribeReason"/> renders.</summary>
    public const int MaxReasonBytes = 256;

    /// <summary>The server's own close for a client that broke a rule: the error code, any TLS alert and the rule.</summary>
    /// <param name="violation">The close.</param>
    /// <returns>The note.</returns>
    public static string DescribeViolation(QuicViolationClose violation)
    {
        ArgumentNullException.ThrowIfNull(violation);
        var fault = violation.Alert is { } alert
            ? $"on {DescribeTlsAlert(alert)}, transport error {Hexadecimal(violation.ErrorCode)}"
            : DescribeTransportError(violation.ErrorCode);
        return $"surl closed the QUIC connection {fault}: {Escape(Encoding.UTF8.GetBytes(violation.Violation.Message))}";
    }

    /// <summary>
    /// A client's reason phrase as <c>, giving the reason "..."</c>, cut at <see cref="MaxReasonBytes"/>
    /// bytes and saying so; empty when the client gave none.
    /// </summary>
    /// <param name="reason">The bytes the client sent.</param>
    /// <returns>The words to put after the close they belong to.</returns>
    public static string DescribeReason(ReadOnlySpan<byte> reason)
    {
        if (reason.IsEmpty)
        {
            return string.Empty;
        }

        var shown = Math.Min(reason.Length, MaxReasonBytes);
        var cut = shown < reason.Length
            ? string.Create(CultureInfo.InvariantCulture, $" (the first {shown} of its {reason.Length} bytes)")
            : string.Empty;
        return $", giving the reason \"{Escape(reason[..shown])}\"{cut}";
    }

    /// <summary>A client's <c>CONNECTION_CLOSE</c> of the QUIC connection, naming the TLS alert its code carries (RFC 9001 section 4.8).</summary>
    internal static string DescribeClientHandshakeClose(QuicConnectionCloseFrame close)
    {
        var alertNumber = close.ErrorCode - (ulong)QuicTransportErrorCode.CryptoErrorBase;
        string fault;
        if (close.ErrorCode == (ulong)QuicTransportErrorCode.NoError)
        {
            fault = "with NO_ERROR";
        }
        else if (alertNumber <= byte.MaxValue)
        {
            fault = $"on {DescribeTlsAlert((TlsAlert)alertNumber)}, transport error {Hexadecimal(close.ErrorCode)}";
        }
        else
        {
            fault = DescribeTransportError(close.ErrorCode);
        }

        return $"the client closed the QUIC connection {fault}{DescribeReason(close.ReasonPhrase.Span)}";
    }

    private static string DescribeTransportError(ulong code) => Enum.IsDefined((QuicTransportErrorCode)code)
        ? $"with transport error {Hexadecimal(code)} ({(QuicTransportErrorCode)code})"
        : $"with transport error {Hexadecimal(code)}";

    private static string DescribeTlsAlert(TlsAlert alert) =>
        string.Create(CultureInfo.InvariantCulture, $"the TLS alert {alert} ({(byte)alert})");

    private static string Hexadecimal(ulong code) => "0x" + code.ToString("x", CultureInfo.InvariantCulture);

    // Printable ASCII but backslash as itself, CR and LF as \r and \n, every other byte as \xHH.
    private static string Escape(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder(bytes.Length);
        foreach (var value in bytes)
        {
            text.Append(value switch
            {
                (byte)'\r' => @"\r",
                (byte)'\n' => @"\n",
                (byte)'\\' => @"\x5C",
                >= 0x20 and < 0x7F => ((char)value).ToString(),
                _ => @"\x" + value.ToString("X2", CultureInfo.InvariantCulture),
            });
        }

        return text.ToString();
    }
}
