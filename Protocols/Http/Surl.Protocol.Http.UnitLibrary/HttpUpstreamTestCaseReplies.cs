using Surl.HttpMessage;

namespace Surl.Protocol.Http;

/// <summary>
/// One upstream test case's <c>&lt;reply&gt;</c> as the HTTP server half plays it (ADR-0080
/// decision 2): its parts by name as bytes, its <c>&lt;servercmd&gt;</c> lines, the state the
/// case carries from one request to the next, and every byte the server half received.
/// </summary>
/// <remarks>
/// <para>
/// A request is answered with <c>&lt;dataNUM&gt;</c>, or <c>&lt;connectNUM&gt;</c> for
/// <c>CONNECT</c>, as FILEFORMAT.md at tag <c>curl-8_21_0</c> chooses <c>NUM</c>; <c>NUM</c> 0
/// is the unnumbered part. After a part containing <c>swsbounce</c>, the case's next request
/// gets the part numbered one more, whatever it asks for. Parts are sent verbatim, so build
/// them with the case's newline attributes already applied.
/// </para>
/// <para>
/// The state is the case's, not a connection's: one instance serves every connection of one
/// case, and is safe to use from several at once. Never compose it into the shipped
/// <c>surl</c>; it is a test seam that <c>Surl.Conformance.UnitTests</c> composes.
/// </para>
/// </remarks>
public sealed class HttpUpstreamTestCaseReplies
{
    private const string BounceKeyword = "swsbounce";

    private const string CloseKeyword = "swsclose";

    private readonly Dictionary<string, byte[]> parts;
    private readonly Lock gate = new();
    private readonly MemoryStream received = new();
    private readonly List<ReceivedSegment> segments = [];
    private int openedConnections;
    private int? bouncedPartNumber;
    private int negotiateRequestCount;

    /// <summary>
    /// Holds a case's reply for the HTTP server half.
    /// </summary>
    /// <param name="parts">The <c>&lt;reply&gt;</c> parts by name (<c>data</c>, <c>data2</c>, <c>connect</c> ...), each the bytes to send.</param>
    /// <param name="serverCommands">The <c>&lt;servercmd&gt;</c> lines.</param>
    /// <exception cref="NotSupportedException">A line names a command <see cref="SupportedServerCommands"/> lacks.</exception>
    /// <exception cref="FormatException">A <c>writedelay:</c> or <c>skip:</c> line has no non-negative number.</exception>
    /// <param name="postCommands">The <c>&lt;postcmd&gt;</c> lines, or <see langword="null"/> for none: <c>wait [secs]</c> is the one command FILEFORMAT.md gives HTTP.</param>
    /// <exception cref="NotSupportedException">A <c>&lt;postcmd&gt;</c> line is not <c>wait</c>.</exception>
    public HttpUpstreamTestCaseReplies(IReadOnlyDictionary<string, byte[]> parts, IEnumerable<string> serverCommands, IEnumerable<string>? postCommands = null)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(serverCommands);

        this.parts = new Dictionary<string, byte[]>(parts, StringComparer.Ordinal);
        Commands = HttpUpstreamTestCaseServerCommands.Parse(serverCommands);
        PostReplyWait = HttpUpstreamTestCasePostCommands.ParseWait(postCommands ?? []);
    }

    /// <summary>
    /// The first words of the <c>&lt;servercmd&gt;</c> lines the HTTP server half implements:
    /// <c>Testnum</c>, <c>auth_required</c>, <c>connection-monitor</c>, <c>idle</c>, <c>no-expect</c>, <c>skip:</c>,
    /// <c>swsclose</c>, <c>upgrade</c> and <c>writedelay:</c>. A case using any other is skipped
    /// <c>servercmd-unsupported:&lt;command&gt;</c>.
    /// </summary>
    public static IReadOnlySet<string> SupportedServerCommands => HttpUpstreamTestCaseServerCommands.Supported;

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

    internal HttpUpstreamTestCaseServerCommands Commands { get; }

    /// <summary>How long the server half pauses after sending each reply, from <c>&lt;postcmd&gt;</c> <c>wait</c>; zero when none.</summary>
    internal TimeSpan PostReplyWait { get; }

    /// <summary>
    /// Every read the server half made, in the order the reads returned: one line each with the
    /// connection's number (from 1, in accept order), its own read number, the size and the bytes
    /// shown escaped (the first 200 only). A timed-out case's output carries it, so a stall can be
    /// placed on a connection and a read; empty when nothing was read.
    /// </summary>
    public string ReceivedSegmentLog
    {
        get
        {
            lock (gate)
            {
                return string.Join('\n', segments.Select(FormatSegment));
            }
        }
    }

    internal int OpenConnection()
    {
        lock (gate)
        {
            return ++openedConnections;
        }
    }

    internal void RecordReceived(ReadOnlySpan<byte> bytes, int connectionNumber = 0)
    {
        lock (gate)
        {
            received.Write(bytes);
            var readNumber = segments.Count(segment => segment.Connection == connectionNumber) + 1;
            segments.Add(new ReceivedSegment(connectionNumber, readNumber, bytes.ToArray()));
        }
    }

    private static string FormatSegment(ReceivedSegment segment)
    {
        const int shown = 200;
        var text = new System.Text.StringBuilder();
        foreach (var value in segment.Bytes.Take(shown))
        {
            text.Append(value switch
            {
                (byte)'\r' => "\\r",
                (byte)'\n' => "\\n",
                (byte)'\\' => "\\\\",
                < 0x20 or > 0x7e => $"\\x{value:x2}",
                _ => ((char)value).ToString(),
            });
        }

        var more = segment.Bytes.Length > shown ? "..." : string.Empty;

        return $"connection #{segment.Connection} read {segment.ReadNumber} ({segment.Bytes.Length} bytes): {text}{more}";
    }

    private sealed record ReceivedSegment(int Connection, int ReadNumber, byte[] Bytes);

    internal HttpUpstreamTestCaseReply ChooseReply(HttpRequestHead head)
    {
        lock (gate)
        {
            var asked = HttpUpstreamTestCasePartNumber.Of(head, ref negotiateRequestCount);
            var number = bouncedPartNumber ?? asked;
            var prefix = head.Method == "CONNECT" ? "connect" : "data";
            var name = number == 0 ? prefix : prefix + number;
            var bytes = parts.GetValueOrDefault(name);
            bouncedPartNumber = Contains(bytes, BounceKeyword) ? number + 1 : null;

            return new HttpUpstreamTestCaseReply(name, bytes, Commands.ClosesAfterReply || Contains(bytes, CloseKeyword));
        }
    }

    private static bool Contains(byte[]? bytes, string keyword) =>
        bytes is not null && bytes.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(keyword)) >= 0;
}
