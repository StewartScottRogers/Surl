using System.Globalization;
using Surl.Quic;

namespace Surl.Http3;

/// <summary>
/// The exchange log's note of a client's <c>CONNECTION_CLOSE</c>: an HTTP/3 close with
/// <c>H3_NO_ERROR</c>, one with an error, or a QUIC close (RFC 9000 section 19.19; RFC 9114
/// section 8.1), with the reason phrase the client gave.
/// </summary>
internal static class Http3ClientCloseNote
{
    /// <summary>The note of <paramref name="close"/>.</summary>
    /// <param name="close">The client's frame.</param>
    /// <returns>The note.</returns>
    public static string Describe(QuicConnectionCloseFrame close) =>
        $"The client closed {(close.IsApplicationError ? DescribeHttp3Code(close.ErrorCode) : DescribeQuicCode(close.ErrorCode))}{QuicCloseNote.DescribeReason(close.ReasonPhrase.Span)}.";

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
}
