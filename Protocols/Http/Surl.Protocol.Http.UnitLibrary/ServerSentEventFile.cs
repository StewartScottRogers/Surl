using System.Globalization;
using System.Text;

namespace Surl.Protocol.Http;

/// <summary>
/// An event file read into items, and written back as <c>text/event-stream</c> text (WHATWG HTML section 9.2.5 and 9.2.6,
/// ADR-0220 decision 2). The last <c>retry</c> in the file is kept as <see cref="RetryMilliseconds"/>, not in place: it is
/// written once at the head of every response.
/// </summary>
public sealed class ServerSentEventFile
{
    /// <summary>The most bytes a file holds.</summary>
    public const int MaxFileBytes = 1024 * 1024;

    /// <summary>The most events and comment items a stream holds.</summary>
    public const int MaxItems = 10_000;

    /// <summary>The largest <c>retry</c>, in milliseconds.</summary>
    public const int MaxRetryMilliseconds = 3_600_000;

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Creates a file from items already built.</summary>
    /// <param name="items">The items in order; at most <see cref="MaxItems"/>.</param>
    /// <param name="retryMilliseconds">The <c>retry</c> to write at each response's head, or null for none; 0 to 3,600,000.</param>
    /// <exception cref="ArgumentException">There are too many items or the retry is out of range.</exception>
    public ServerSentEventFile(IEnumerable<ServerSentEvent> items, int? retryMilliseconds)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = [.. items];
        if (Items.Count > MaxItems)
        {
            throw new ArgumentException($"The stream holds {Items.Count} items, more than the {MaxItems} it may.", nameof(items));
        }

        if (retryMilliseconds is < 0 or > MaxRetryMilliseconds)
        {
            throw new ArgumentException($"The retry must be 0 to {MaxRetryMilliseconds} milliseconds.", nameof(retryMilliseconds));
        }

        RetryMilliseconds = retryMilliseconds;
    }

    /// <summary>The events and comment items, in file order.</summary>
    public IReadOnlyList<ServerSentEvent> Items { get; }

    /// <summary>The last <c>retry</c> of the file in milliseconds; null when it had none.</summary>
    public int? RetryMilliseconds { get; }

    /// <summary>Reads an event file given as text.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The file.</returns>
    /// <exception cref="FormatException">The file is refused; the message names the cause and never the file's text.</exception>
    public static ServerSentEventFile Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Parse(Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Reads an event file given as UTF-8 bytes, with or without a leading byte order mark.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The file.</returns>
    /// <exception cref="FormatException">The file is refused; the message names the cause and never the file's text.</exception>
    public static ServerSentEventFile Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxFileBytes)
        {
            throw new FormatException($"the file holds more than {MaxFileBytes} bytes");
        }

        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new FormatException("the file is not valid UTF-8");
        }

        var reader = new BlockReader();
        reader.ReadLines(text.StartsWith('﻿') ? text[1..] : text);
        return new ServerSentEventFile(reader.Items, reader.RetryMilliseconds);
    }

    /// <summary>The text written once at the head of each response: <c>retry: &lt;ms&gt;</c> and a blank line; empty with no retry.</summary>
    /// <returns>The text.</returns>
    public string RetryHeadText() => RetryMilliseconds is { } retry ? FormattableString.Invariant($"retry: {retry}\n\n") : string.Empty;

    /// <summary>Writes the retry head and then every item as UTF-8 stream text, LF line endings only.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToBytes()
    {
        var text = new StringBuilder(RetryHeadText());
        foreach (var item in Items)
        {
            text.Append(item.ToText());
        }

        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private sealed class PendingBlock
    {
        public List<string> Data { get; } = [];

        public List<string> Comments { get; } = [];

        public string? Id { get; set; }

        public string? EventType { get; set; }
    }

    private sealed class BlockReader
    {
        private readonly List<(int Number, string Text)> block = [];
        private int lineNumber;

        public List<ServerSentEvent> Items { get; } = [];

        public int? RetryMilliseconds { get; private set; }

        public void ReadLines(string text)
        {
            var position = 0;
            while (position < text.Length)
            {
                var found = text.AsSpan(position).IndexOfAny('\r', '\n');
                var length = found < 0 ? text.Length - position : found;
                var line = text.Substring(position, length);
                position += length;
                if (found >= 0)
                {
                    position += text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n' ? 2 : 1;
                }

                lineNumber++;
                if (line.Length == 0)
                {
                    EndBlock();
                }
                else
                {
                    block.Add((lineNumber, line));
                }
            }

            if (block.Count > 0)
            {
                throw new FormatException($"line {block[^1].Number}: the last event is not followed by a blank line");
            }
        }

        private void EndBlock()
        {
            if (block.Count == 0)
            {
                return;
            }

            var pending = new PendingBlock();
            foreach (var (number, line) in block)
            {
                ReadLine(number, line, pending);
            }

            var firstLine = block[0].Number;
            block.Clear();
            AddItem(firstLine, pending);
        }

        private void ReadLine(int number, string line, PendingBlock pending)
        {
            if (line[0] == ':')
            {
                pending.Comments.Add(DropOneSpace(line[1..]));
                return;
            }

            var colon = line.IndexOf(':', StringComparison.Ordinal);
            var name = colon < 0 ? line : line[..colon];
            var value = colon < 0 ? string.Empty : DropOneSpace(line[(colon + 1)..]);
            switch (name)
            {
                case "data":
                    pending.Data.Add(value);
                    break;
                case "event":
                    pending.EventType = value;
                    break;
                case "id":
                    pending.Id = value.Contains('\0', StringComparison.Ordinal) ? pending.Id : value;
                    break;
                case "retry":
                    RetryMilliseconds = ReadRetry(number, value);
                    break;
                default:
                    break;
            }
        }

        private void AddItem(int firstLine, PendingBlock pending)
        {
            var data = pending.Data;
            var comments = pending.Comments;
            var (id, eventType) = (pending.Id, pending.EventType);
            ServerSentEvent item;
            try
            {
                if (data.Count > 0)
                {
                    item = ServerSentEvent.CreateEvent(string.Join('\n', data), id, eventType);
                }
                else if (comments.Count > 0)
                {
                    item = ServerSentEvent.CreateComment(string.Join('\n', comments));
                }
                else
                {
                    return;
                }
            }
            catch (ArgumentException)
            {
                throw new FormatException($"line {firstLine}: an event's data is more than {ServerSentEvent.MaxDataBytes} bytes");
            }

            if (Items.Count >= MaxItems)
            {
                throw new FormatException($"line {firstLine}: the file holds more than {MaxItems} events and comment items");
            }

            Items.Add(item);
        }

        private static int ReadRetry(int number, string value)
        {
            if (value.Length == 0 || !value.All(char.IsAsciiDigit))
            {
                throw new FormatException($"line {number}: a retry is not digits");
            }

            if (value.Length > 7 || int.Parse(value, CultureInfo.InvariantCulture) > MaxRetryMilliseconds)
            {
                throw new FormatException($"line {number}: a retry is past {MaxRetryMilliseconds} milliseconds");
            }

            return int.Parse(value, CultureInfo.InvariantCulture);
        }

        private static string DropOneSpace(string value) => value.StartsWith(' ') ? value[1..] : value;
    }
}
