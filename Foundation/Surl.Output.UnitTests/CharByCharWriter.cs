using System.Text;

namespace Surl.Output;

/// <summary>
/// A writer that appends a string one character at a time, so two unsynchronised writers
/// running at once would mix their characters.
/// </summary>
/// <remarks>
/// It never calls <see cref="Thread.Yield"/>. The callers write while holding the lock under
/// test, and on a loaded macOS machine a thread that yields there waits more than a second to
/// run again, which made these tests run for more than ten minutes (BL-3015). The overlap
/// comes from <see cref="ConcurrentExchangeThreads"/> instead.
/// </remarks>
internal sealed class CharByCharWriter : TextWriter
{
    private readonly StringBuilder text = new();
    private readonly Lock textLock = new();

    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value)
    {
        lock (textLock)
        {
            text.Append(value);
        }
    }

    public override void Write(string? value)
    {
        foreach (var character in value ?? string.Empty)
        {
            Write(character);
        }
    }

    public override string ToString()
    {
        lock (textLock)
        {
            return text.ToString();
        }
    }
}
