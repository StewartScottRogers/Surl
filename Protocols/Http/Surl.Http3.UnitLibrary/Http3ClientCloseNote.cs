using System.Globalization;
using System.Text;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// The exchange log's note of a client's <c>CONNECTION_CLOSE</c>: an HTTP/3 close with
/// <c>H3_NO_ERROR</c>, one with an error, or a QUIC close (RFC 9000 section 19.19; RFC 9114
/// section 8.1), with the reason phrase the client gave.
/// </summary>
internal static class Http3ClientCloseNote
{
    /// <summary>The most bytes of a reason phrase the note renders.</summary>
    public const int MaxReasonBytes = 256;

    /// <summary>The note of <paramref name="close"/>.</summary>
    /// <param name="close">The client's frame.</param>
    /// <returns>The note.</returns>
    public static string Describe(QuicConnectionCloseFrame close) =>
        $"The client closed {(close.IsApplicationError ? DescribeHttp3Code(close.ErrorCode) : DescribeQuicCode(close.ErrorCode))}{DescribeReason(close.ReasonPhrase.Span)}.";

    private static string DescribeHttp3Code(ulong code)
    {
        if (code == (ulong)Http3ErrorCode.NoError)
        {
            return "the HTTP/3 connection with H3_NO_ERROR";
        }

        var name = Enum.IsDefined((Http3ErrorCode)code) ? ((Http3ErrorCode)code).ToString() : Hexadecimal(code);
        return $"the HTTP/3 connection with the error {name}";
    }

    private static string DescribeQuicCode(ulong code) => code == (ulong)QuicTransportErrorCode.NoError
        ? "the QUIC connection with NO_ERROR"
        : $"the QUIC connection with transport error {Hexadecimal(code)}";

    private static string Hexadecimal(ulong code) => "0x" + code.ToString("x", CultureInfo.InvariantCulture);

    // The client chose these bytes (ADR-0006 section 3): printable ASCII but backslash as itself,
    // CR and LF as \r and \n, every other byte as \xHH, and no more than MaxReasonBytes of them.
    private static string DescribeReason(ReadOnlySpan<byte> reason)
    {
        if (reason.IsEmpty)
        {
            return string.Empty;
        }

        var shown = Math.Min(reason.Length, MaxReasonBytes);
        var text = new StringBuilder(", giving the reason \"");
        foreach (var value in reason[..shown])
        {
            text.Append(RenderByte(value));
        }

        text.Append('"');
        if (shown < reason.Length)
        {
            text.Append(CultureInfo.InvariantCulture, $" (the first {shown} of its {reason.Length} bytes)");
        }

        return text.ToString();
    }

    internal static string RenderByte(byte value) => value switch
    {
        (byte)'\r' => @"\r",
        (byte)'\n' => @"\n",
        (byte)'\\' => @"\x5C",
        >= 0x20 and < 0x7F => ((char)value).ToString(),
        _ => @"\x" + value.ToString("X2", CultureInfo.InvariantCulture),
    };
}
