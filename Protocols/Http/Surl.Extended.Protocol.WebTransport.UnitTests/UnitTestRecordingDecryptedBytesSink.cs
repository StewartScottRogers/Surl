using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>A decrypted-bytes sink that keeps what it was told as Latin-1 text, so a test can look for a path or a payload.</summary>
internal sealed class UnitTestRecordingDecryptedBytesSink : IDecryptedBytesSink
{
    private readonly List<string> received = [];
    private readonly List<string> sent = [];

    public string[] Texts { get { lock (received) { return [.. received]; } } }

    public bool HasReceived(string text) => Texts.Any(entry => entry.Contains(text, StringComparison.Ordinal));

    /// <summary>Whether a write of bytes holding <paramref name="hex"/> has begun.</summary>
    public bool HasBegunSending(string hex)
    {
        var text = Encoding.Latin1.GetString(Convert.FromHexString(hex));
        lock (sent)
        {
            return sent.Any(entry => entry.Contains(text, StringComparison.Ordinal));
        }
    }

    public void Received(ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes)
    {
        lock (received)
        {
            received.Add(Encoding.Latin1.GetString(bytes));
        }
    }

    public void Sent(ExchangeBytesLayer layer, long? streamId, ReadOnlySpan<byte> bytes)
    {
        lock (sent)
        {
            sent.Add(Encoding.Latin1.GetString(bytes));
        }
    }
}
