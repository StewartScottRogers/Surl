namespace Surl.Cli;

/// <summary>
/// Reads one <c>--sse &lt;path&gt;=&lt;file&gt;</c> argument (ADR-0220 decision 11) into a <see cref="ConfiguredEventStream"/>.
/// The argument splits at its first <c>=</c>. Every refusal follows <c>option &lt;name&gt;: </c>.
/// </summary>
internal static class ConfiguredEventStreamReader
{
    /// <summary>The most <c>--sse</c> options one run holds (ADR-0220 decision 11).</summary>
    public const int MaxStreams = 64;

    /// <summary>An item with no <c>=</c>, or nothing after it.</summary>
    public const string NeedsPathAndFile = "needs <path>=<file>";

    /// <summary>A stream path that does not start with <c>/</c>.</summary>
    public const string PathMustStartWithSlash = "the stream path must start with /";

    /// <summary>A stream path holding <c>*</c>, <c>?</c>, <c>#</c>, a space or a control character.</summary>
    public const string PathHoldsForbiddenCharacter = "the stream path must not hold *, ?, #, a space or a control character";

    /// <summary>A stream path an earlier <c>--sse</c> gave.</summary>
    public const string PathGivenTwice = "the stream path is given twice";

    /// <summary>An <c>--sse</c> past <see cref="MaxStreams"/>.</summary>
    public const string TooManyStreams = "no more than 64 streams";

    /// <summary><see cref="Read"/> with its argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredEventStream> Reading = new(
        Read,
        new("stream", "<path>=<file>, where the path starts with / and the file holds the stream's events as text/event-stream text"));

    /// <summary>Reads one <c>--sse</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The stream, when accepted; an empty placeholder otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? Read(string argument, out ConfiguredEventStream value)
    {
        ArgumentNullException.ThrowIfNull(argument);
        value = new(string.Empty, string.Empty);
        var equals = argument.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0 || equals == argument.Length - 1)
        {
            return NeedsPathAndFile;
        }

        var path = argument[..equals];
        if (!path.StartsWith('/'))
        {
            return PathMustStartWithSlash;
        }

        if (path.Any(character => character is '*' or '?' or '#' or ' ' || char.IsControl(character)))
        {
            return PathHoldsForbiddenCharacter;
        }

        value = new(path, argument[(equals + 1)..]);
        return null;
    }

    /// <summary>
    /// Finds why the newest of the streams read so far is refused: it is past <see cref="MaxStreams"/>, or an earlier one has its path.
    /// </summary>
    /// <param name="streams">Every stream read so far, in command-line order, the newest last.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(IReadOnlyList<ConfiguredEventStream> streams)
    {
        ArgumentNullException.ThrowIfNull(streams);
        if (streams.Count > MaxStreams)
        {
            return TooManyStreams;
        }

        var latest = streams[^1].StreamPath;
        return streams.Take(streams.Count - 1).Any(earlier => earlier.StreamPath == latest) ? PathGivenTwice : null;
    }
}
