using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Amqp1.UnitTests;

/// <summary>
/// A log that cancels <paramref name="cancellation"/> when a note starting with
/// <paramref name="notePrefix"/> is written, as a limit running out at that very moment would.
/// </summary>
internal sealed class CancellingExchangeLog(CancellationTokenSource cancellation, string notePrefix) : IExchangeLog
{
    /// <summary>Every note written, in order.</summary>
    public List<string> Notes { get; } = [];

    public void BytesReceived(ReadOnlySpan<byte> bytes)
    {
    }

    public void BytesSent(ReadOnlySpan<byte> bytes)
    {
    }

    public void Note(string text)
    {
        Notes.Add(text);
        if (text.StartsWith(notePrefix, StringComparison.Ordinal))
        {
            cancellation.Cancel();
        }
    }
}
