using System.Text;

namespace Surl.Protocol.Http;

/// <summary>
/// One item of a <c>text/event-stream</c> (WHATWG HTML section 9.2.5, ADR-0220 decision 2): an event with data, or a comment
/// item (keep-alive text a test wrote on purpose). Immutable; line endings inside data and comments are always LF.
/// </summary>
public sealed class ServerSentEvent
{
    /// <summary>The most bytes of UTF-8 one event's data holds.</summary>
    public const int MaxDataBytes = 64 * 1024;

    private ServerSentEvent(string? id, string? eventType, string? data, string? comment)
    {
        Id = id;
        EventType = eventType;
        Data = data;
        Comment = comment;
    }

    /// <summary>The event's <c>id</c>; null when it has none; empty when it resets the client's last event ID.</summary>
    public string? Id { get; }

    /// <summary>The event's <c>event</c> type; null for the default type, <c>message</c>.</summary>
    public string? EventType { get; }

    /// <summary>The event's data, its lines joined with LF; null for a comment item.</summary>
    public string? Data { get; }

    /// <summary>The comment item's text, its lines joined with LF; null for an event.</summary>
    public string? Comment { get; }

    /// <summary>Whether this is a comment item and not an event.</summary>
    public bool IsComment => Comment is not null;

    /// <summary>Creates an event.</summary>
    /// <param name="data">The data; LF separates lines, and CRLF and CR are read as LF.</param>
    /// <param name="id">The <c>id</c>, or null for none; it may not hold CR, LF or NUL.</param>
    /// <param name="eventType">The <c>event</c> type, or null, empty or <c>message</c> for the default; it may not hold CR, LF or NUL.</param>
    /// <returns>The event.</returns>
    /// <exception cref="ArgumentException">An argument is one an event cannot hold; the message says which.</exception>
    public static ServerSentEvent CreateEvent(string data, string? id = null, string? eventType = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        RejectLineBreakOrNull(id, nameof(id));
        RejectLineBreakOrNull(eventType, nameof(eventType));
        var lineData = NormalizeLineEndings(data);
        var size = Encoding.UTF8.GetByteCount(lineData);
        if (size > MaxDataBytes)
        {
            throw new ArgumentException($"The data holds {size} bytes, more than the {MaxDataBytes} an event holds.", nameof(data));
        }

        var type = string.IsNullOrEmpty(eventType) || eventType == "message" ? null : eventType;
        return new ServerSentEvent(id, type, lineData, null);
    }

    /// <summary>Creates a comment item.</summary>
    /// <param name="comment">The text; LF separates lines, and CRLF and CR are read as LF.</param>
    /// <returns>The comment item.</returns>
    public static ServerSentEvent CreateComment(string comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        return new ServerSentEvent(null, null, null, NormalizeLineEndings(comment));
    }

    /// <summary>Writes the item as stream text: LF line endings, one blank line after it (ADR-0220 decision 2).</summary>
    /// <returns>The text.</returns>
    public string ToText()
    {
        var text = new StringBuilder();
        if (IsComment)
        {
            AppendLines(text, string.Empty, Comment!);
        }
        else
        {
            if (Id is not null)
            {
                AppendField(text, "id", Id);
            }

            if (EventType is not null)
            {
                AppendField(text, "event", EventType);
            }

            AppendLines(text, "data", Data!);
        }

        return text.Append('\n').ToString();
    }

    /// <summary>Writes the item as UTF-8 stream text.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToBytes() => Encoding.UTF8.GetBytes(ToText());

    private static void AppendLines(StringBuilder text, string name, string lines)
    {
        foreach (var line in lines.Split('\n'))
        {
            AppendField(text, name, line);
        }
    }

    private static void AppendField(StringBuilder text, string name, string value)
    {
        text.Append(name).Append(':');
        if (value.Length > 0)
        {
            text.Append(' ').Append(value);
        }

        text.Append('\n');
    }

    private static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static void RejectLineBreakOrNull(string? value, string name)
    {
        if (value is not null && value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
        {
            throw new ArgumentException("The value may not hold a line break or NUL.", name);
        }
    }
}
