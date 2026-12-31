using System.Text;
using Surl.HttpMessage;

namespace Surl.Protocol.Rtsp;

/// <summary>
/// One upstream test case's <c>&lt;reply&gt;</c> as the RTSP server half plays it (ADR-0080
/// decision 2): its parts by name as bytes, the bounce state the case carries from one request
/// to the next, and every byte the server half received.
/// </summary>
/// <remarks>
/// <para>
/// A request is answered as upstream's <c>rtspd.c</c> at tag <c>curl-8_21_0</c> answers it: the
/// test number is the run of digits after the Request-URI's last <c>/</c>, non-digits before it
/// skipped; over 10000 its remainder by 10000 picks <c>&lt;dataNUM&gt;</c>, otherwise
/// <c>&lt;data&gt;</c>. After a part containing <c>swsbounce</c>, the next request gets the part
/// numbered one more than that one. Parts are sent verbatim, so build them with the case's newline
/// attributes already applied.
/// </para>
/// <para>
/// The state is the case's, not a connection's: one instance serves every connection of one case,
/// and is safe to use from several at once. Never compose it into the shipped <c>surl</c>.
/// </para>
/// </remarks>
public sealed class RtspUpstreamTestCaseReplies
{
    private readonly Dictionary<string, byte[]> parts;
    private readonly Lock gate = new();
    private readonly MemoryStream received = new();
    private int? bouncedPartNumber;

    /// <summary>
    /// Holds a case's reply for the RTSP server half.
    /// </summary>
    /// <param name="parts">The <c>&lt;reply&gt;</c> parts by name (<c>data</c>, <c>data2</c> ...), each the bytes to send.</param>
    public RtspUpstreamTestCaseReplies(IReadOnlyDictionary<string, byte[]> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);

        this.parts = new Dictionary<string, byte[]>(parts, StringComparer.Ordinal);
    }

    /// <summary>
    /// Every byte the server half read from its connections, in the order they arrived: what
    /// the case's <c>&lt;protocol&gt;</c> is checked against.
    /// </summary>
    public byte[] ReceivedBytes
    {
        get
        {
            lock (gate)
            {
                return received.ToArray();
            }
        }
    }

    internal void RecordReceived(ReadOnlySpan<byte> bytes)
    {
        lock (gate)
        {
            received.Write(bytes);
        }
    }

    // The bytes to send; null when the case has no such part.
    internal byte[]? ChooseReply(HttpRequestHead head)
    {
        lock (gate)
        {
            var number = bouncedPartNumber ?? PartNumberOf(head.RequestTarget);
            var bytes = parts.GetValueOrDefault(number == 0 ? "data" : "data" + number);
            bouncedPartNumber = Contains(bytes, "swsbounce") ? number + 1 : null;

            return bytes;
        }
    }

    internal static bool Contains(byte[]? bytes, string keyword) =>
        bytes is not null && bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(keyword)) >= 0;

    private static int PartNumberOf(string target)
    {
        var digits = new string(target[(target.LastIndexOf('/') + 1)..]
            .SkipWhile(character => !char.IsAsciiDigit(character))
            .TakeWhile(char.IsAsciiDigit)
            .SkipWhile(digit => digit == '0')
            .ToArray());

        // Over 10000 means five digits or more once leading zeros go; 10000 itself leaves 0.
        return digits.Length > 4 ? int.Parse(digits[^4..], provider: null) : 0;
    }
}
