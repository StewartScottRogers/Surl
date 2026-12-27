using System.Collections.Frozen;
using System.Text;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// Reads one command line, its line ending already removed (ADR-0234 decision 2): words are split
/// at spaces, the name is lower case and case-sensitive, and each command has its word count,
/// numbers, keys of 1 to 250 bytes and <c>noreply</c>.
/// </summary>
public static class MemcachedCommandLine
{
    /// <summary>The longest key.</summary>
    public const int MaxKeyByteCount = 250;

    /// <summary>The longest data block a storage line may declare.</summary>
    public const int MaxDeclaredByteCount = 2147483645;

    private static readonly FrozenDictionary<string, CommandShape> Shapes = new Dictionary<string, CommandShape>
    {
        ["set"] = Storage(MemcachedVerb.Set, 5),
        ["add"] = Storage(MemcachedVerb.Add, 5),
        ["replace"] = Storage(MemcachedVerb.Replace, 5),
        ["append"] = Storage(MemcachedVerb.Append, 5),
        ["prepend"] = Storage(MemcachedVerb.Prepend, 5),
        ["cas"] = Storage(MemcachedVerb.Cas, 6),
        ["get"] = new(MemcachedVerb.Get, 2, int.MaxValue, false, ReadRetrieval),
        ["gets"] = new(MemcachedVerb.Gets, 2, int.MaxValue, false, ReadRetrieval),
        ["gat"] = new(MemcachedVerb.Gat, 2, int.MaxValue, false, ReadTouchingRetrieval),
        ["gats"] = new(MemcachedVerb.Gats, 2, int.MaxValue, false, ReadTouchingRetrieval),
        ["delete"] = new(MemcachedVerb.Delete, 2, 4, true, ReadDelete),
        ["incr"] = new(MemcachedVerb.Incr, 3, 4, true, ReadArithmetic),
        ["decr"] = new(MemcachedVerb.Decr, 3, 4, true, ReadArithmetic),
        ["touch"] = new(MemcachedVerb.Touch, 3, 4, true, ReadTouch),
        ["flush_all"] = new(MemcachedVerb.FlushAll, 1, 3, true, ReadFlushAll),
        ["version"] = new(MemcachedVerb.Version, 1, int.MaxValue, false, ReadNameAlone),
        ["verbosity"] = new(MemcachedVerb.Verbosity, 2, 3, true, ReadVerbosity),
        ["stats"] = new(MemcachedVerb.Stats, 1, int.MaxValue, false, ReadStats),
        ["quit"] = new(MemcachedVerb.Quit, 1, int.MaxValue, false, ReadNameAlone),
    }.ToFrozenDictionary();

    private delegate MemcachedCommandLineOutcome ArgumentReading(MemcachedCommand command, List<byte[]> words);

    /// <summary>Reads <paramref name="line"/>.</summary>
    /// <param name="line">The line without its CR LF.</param>
    /// <returns>The command, the refusal to answer, or that the connection is closed.</returns>
    public static MemcachedCommandLineOutcome Read(ReadOnlySpan<byte> line)
    {
        var words = SplitAtSpaces(line);

        if (words.Count == 0 || !Shapes.TryGetValue(Encoding.Latin1.GetString(words[0]), out var shape))
        {
            return ReadUnknownName(words);
        }

        if (words.Count < shape.MinWords || words.Count > shape.MaxWords)
        {
            return MemcachedCommandLineOutcome.Refused(MemcachedReplyLines.Error);
        }

        var command = new MemcachedCommand { Verb = shape.Verb, NoReply = AsksForNoReply(shape, words) };
        return shape.ReadArguments(command, words);
    }

    /// <summary>Whether <paramref name="word"/> is the name of a command answered.</summary>
    internal static bool IsCommandName(ReadOnlySpan<byte> word) => Shapes.ContainsKey(Encoding.Latin1.GetString(word));

    private static CommandShape Storage(MemcachedVerb verb, int words) => new(verb, words, words + 1, true, ReadStorage);

    /// <summary>The words of <paramref name="line"/>, split at spaces alone; runs of them count as one.</summary>
    internal static List<byte[]> SplitAtSpaces(ReadOnlySpan<byte> line)
    {
        var words = new List<byte[]>();

        foreach (var range in line.Split((byte)' '))
        {
            if (!line[range].IsEmpty)
            {
                words.Add(line[range].ToArray());
            }
        }

        return words;
    }

    private static MemcachedCommandLineOutcome ReadUnknownName(List<byte[]> words) =>
        words.Count > 0 && words[^1].AsSpan().StartsWith("HTTP/"u8)
            ? MemcachedCommandLineOutcome.CloseConnection
            : MemcachedCommandLineOutcome.Refused(MemcachedReplyLines.Error);

    // "delete noreply" deletes the key "noreply": delete takes noreply only after a key.
    private static bool AsksForNoReply(CommandShape shape, List<byte[]> words) =>
        shape.TakesNoReply
        && words.Count > (shape.Verb == MemcachedVerb.Delete ? 2 : 1)
        && words[^1].AsSpan().SequenceEqual("noreply"u8);

    private static MemcachedCommandLineOutcome Refuse(MemcachedCommand command, string refusalLine) =>
        MemcachedCommandLineOutcome.Refused(refusalLine, command.NoReply);

    private static MemcachedCommandLineOutcome AcceptKeys(MemcachedCommand command, IReadOnlyList<byte[]> keys) =>
        keys.Any(key => key.Length > MaxKeyByteCount)
            ? Refuse(command, MemcachedReplyLines.BadCommandLineFormat)
            : MemcachedCommandLineOutcome.Accepted(command with { Keys = keys });

    private static MemcachedCommandLineOutcome ReadStorage(MemcachedCommand command, List<byte[]> words)
    {
        var unique = 0UL;

        if (!MemcachedNumbers.TryReadUnsignedKeepingLow32Bits(words[2], out var flags)
            || !MemcachedNumbers.TryReadSignedKeepingLow32Bits(words[3], out var expTime)
            || !MemcachedNumbers.TryReadUnsigned(words[4], MaxDeclaredByteCount, out var byteCount)
            || (command.Verb == MemcachedVerb.Cas && !MemcachedNumbers.TryReadUnsigned(words[5], ulong.MaxValue, out unique)))
        {
            return Refuse(command, MemcachedReplyLines.BadCommandLineFormat);
        }

        var numbered = command with { Flags = flags, ExpTime = expTime, ByteCount = (int)byteCount, Unique = unique };
        return AcceptKeys(numbered, [words[1]]);
    }

    private static MemcachedCommandLineOutcome ReadRetrieval(MemcachedCommand command, List<byte[]> words) =>
        AcceptKeys(command, words[1..]);

    private static MemcachedCommandLineOutcome ReadTouchingRetrieval(MemcachedCommand command, List<byte[]> words) =>
        MemcachedNumbers.TryReadSignedKeepingLow32Bits(words[1], out var expTime)
            ? AcceptKeys(command with { ExpTime = expTime }, words[2..])
            : Refuse(command, MemcachedReplyLines.InvalidExptime);

    private static MemcachedCommandLineOutcome ReadDelete(MemcachedCommand command, List<byte[]> words) =>
        Encoding.Latin1.GetString([.. words.Skip(2).SelectMany(word => word.Prepend((byte)' '))]) is "" or " 0" or " noreply" or " 0 noreply"
            ? AcceptKeys(command, [words[1]])
            : Refuse(command, MemcachedReplyLines.DeleteUsage);

    private static MemcachedCommandLineOutcome ReadArithmetic(MemcachedCommand command, List<byte[]> words)
    {
        // A long key is refused before a bad number is, as memcached checks them.
        var keyed = AcceptKeys(command, [words[1]]);

        if (keyed.Command is null)
        {
            return keyed;
        }

        return MemcachedNumbers.TryReadUnsigned(words[2], ulong.MaxValue, out var delta)
            ? MemcachedCommandLineOutcome.Accepted(keyed.Command with { Delta = delta })
            : Refuse(command, MemcachedReplyLines.InvalidDelta);
    }

    private static MemcachedCommandLineOutcome ReadTouch(MemcachedCommand command, List<byte[]> words)
    {
        var keyed = AcceptKeys(command, [words[1]]);

        if (keyed.Command is null)
        {
            return keyed;
        }

        return MemcachedNumbers.TryReadSignedKeepingLow32Bits(words[2], out var expTime)
            ? MemcachedCommandLineOutcome.Accepted(keyed.Command with { ExpTime = expTime })
            : Refuse(command, MemcachedReplyLines.InvalidExptime);
    }

    private static MemcachedCommandLineOutcome ReadFlushAll(MemcachedCommand command, List<byte[]> words)
    {
        var delay = 0;
        var wordsBeforeNoReply = words.Count - (command.NoReply ? 1 : 0);

        return wordsBeforeNoReply < 2 || MemcachedNumbers.TryReadSignedKeepingLow32Bits(words[1], out delay)
            ? MemcachedCommandLineOutcome.Accepted(command with { ExpTime = delay })
            : Refuse(command, MemcachedReplyLines.InvalidExptime);
    }

    private static MemcachedCommandLineOutcome ReadVerbosity(MemcachedCommand command, List<byte[]> words) =>
        MemcachedNumbers.TryReadUnsigned(words[1], uint.MaxValue, out _)
            ? MemcachedCommandLineOutcome.Accepted(command)
            : Refuse(command, MemcachedReplyLines.BadCommandLineFormat);

    private static MemcachedCommandLineOutcome ReadStats(MemcachedCommand command, List<byte[]> words) =>
        MemcachedCommandLineOutcome.Accepted(command with { Arguments = words[1..] });

    private static MemcachedCommandLineOutcome ReadNameAlone(MemcachedCommand command, List<byte[]> words) =>
        MemcachedCommandLineOutcome.Accepted(command);

    private sealed record CommandShape(
        MemcachedVerb Verb, int MinWords, int MaxWords, bool TakesNoReply, ArgumentReading ReadArguments);
}
