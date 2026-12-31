using System.Globalization;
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
/// Each <c>rtp: part [num] channel [c] size [s] size_err [e]</c> server command (<c>size_err</c> optional) whose
/// part is the one chosen adds one interleaved frame after the reply, as <c>rtspd</c> builds it: <c>$</c>, the
/// channel's low byte, the 16-bit big-endian length <c>s + e</c>, then <c>s</c> bytes of <c>$_1234\n\0Rsdf</c>
/// repeated.
/// </para>
/// <para>
/// The state is the case's, not a connection's: one instance serves every connection of one case,
/// and is safe to use from several at once. Never compose it into the shipped <c>surl</c>.
/// </para>
/// </remarks>
public sealed class RtspUpstreamTestCaseReplies
{
    private const string RtpCommand = "rtp:";

    private readonly List<RtpFrame> rtpFrames;
    private readonly Dictionary<string, byte[]> parts;
    private readonly Lock gate = new();
    private readonly MemoryStream received = new();
    private int? bouncedPartNumber;

    /// <summary>
    /// Holds a case's reply for the RTSP server half.
    /// </summary>
    /// <param name="parts">The <c>&lt;reply&gt;</c> parts by name (<c>data</c>, <c>data2</c> ...), each the bytes to send.</param>
    /// <param name="serverCommands">The <c>&lt;servercmd&gt;</c> lines, or <see langword="null"/> for none.</param>
    /// <exception cref="NotSupportedException">A line names a command <see cref="SupportedServerCommands"/> lacks.</exception>
    /// <exception cref="FormatException">An <c>rtp:</c> line is not written as <c>rtspd</c> reads it.</exception>
    public RtspUpstreamTestCaseReplies(IReadOnlyDictionary<string, byte[]> parts, IEnumerable<string>? serverCommands = null)
    {
        ArgumentNullException.ThrowIfNull(parts);

        this.parts = new Dictionary<string, byte[]>(parts, StringComparer.Ordinal);
        rtpFrames = (serverCommands ?? [])
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#') && line.Split(' ', '\t')[0] != "Testnum")
            .Select(ParseRtpFrame)
            .ToList();
    }

    /// <summary>
    /// The first words of the <c>&lt;servercmd&gt;</c> lines the RTSP server half implements: <c>Testnum</c>
    /// and <c>rtp:</c>.
    /// </summary>
    public static IReadOnlySet<string> SupportedServerCommands { get; } = new HashSet<string>(["Testnum", RtpCommand], StringComparer.Ordinal);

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

    // The reply to send, null when the case has no such part, and the RTP frames that follow it.
    internal (byte[]? Bytes, byte[] RtpFrames) ChooseReply(HttpRequestHead head)
    {
        lock (gate)
        {
            var number = bouncedPartNumber ?? PartNumberOf(head.RequestTarget);
            var bytes = parts.GetValueOrDefault(number == 0 ? "data" : "data" + number);
            bouncedPartNumber = Contains(bytes, "swsbounce") ? number + 1 : null;

            return (bytes, rtpFrames.Where(frame => frame.PartNumber == number).SelectMany(frame => frame.Bytes).ToArray());
        }
    }

    private static RtpFrame ParseRtpFrame(string line)
    {
        var words = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words[0] != RtpCommand)
        {
            throw new NotSupportedException($"The RTSP server half does not implement the server command '{words[0]}' (servercmd-unsupported:{words[0]}).");
        }

        if (!HasRtpKeywords(words)
            || !TryNumber(words[2], out var partNumber)
            || !TryNumber(words[4], out var channel)
            || !ushort.TryParse(words[6], NumberStyles.None, CultureInfo.InvariantCulture, out var size)
            || !TrySizeError(words, out var sizeError))
        {
            throw new FormatException($"The server command '{line}' is not 'rtp: part <num> channel <num> size <num> [size_err <num>]'.");
        }

        return new RtpFrame(partNumber, BuildRtpFrame(channel, size, sizeError));
    }

    private static bool HasRtpKeywords(string[] words) =>
        words.Length is 7 or 9 && words[1] == "part" && words[3] == "channel" && words[5] == "size";

    // size_err is optional and 0 without it.
    private static bool TrySizeError(string[] words, out int sizeError)
    {
        sizeError = 0;

        return words.Length == 7
            || (words[7] == "size_err" && int.TryParse(words[8], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out sizeError));
    }

    private static byte[] BuildRtpFrame(int channel, int size, int sizeError)
    {
        var filler = "$_1234\n\0Rsdf"u8;
        var frame = new byte[4 + size];
        var length = size + sizeError;
        frame[0] = (byte)'$';
        frame[1] = (byte)channel;
        frame[2] = (byte)(length >> 8);
        frame[3] = (byte)length;
        for (var index = 0; index < size; index++)
        {
            frame[4 + index] = filler[index % filler.Length];
        }

        return frame;
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private sealed record RtpFrame(int PartNumber, byte[] Bytes);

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
