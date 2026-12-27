using System.Buffers;
using System.Runtime.InteropServices;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// The <see cref="IReceivedBytesRedactor"/> of a memcached connection (ADR-0234 decision 6): it
/// follows lines and data blocks across reads, and writes the data block of a <c>set</c> that may
/// carry a password, and that line's <c>bytes</c> word, as <see cref="LineBytesRedactor.SecretMask"/>.
/// </summary>
/// <remarks>
/// Those are every <c>set</c> of the key <c>auth</c>, and, on a connection that needs a login, every
/// <c>set</c> until the server has sent <c>STORED</c>. Until then a line whose first word is not a
/// command name is masked whole, as is such a line after a secret <c>set</c> that was refused or
/// whose block did not end where it said: it may be the rest of a password.
/// </remarks>
/// <param name="needsLogin">Whether the connection must log in before its first command.</param>
internal sealed class MemcachedReceivedBytesRedactor(bool needsLogin) : IReceivedBytesRedactor
{
    private readonly List<byte> line = [];
    private readonly byte[] terminator = new byte[2];
    private bool awaitsLogin = needsLogin;
    private long blockRemaining;
    private int terminatorRemaining;
    private bool masksBlock;
    private bool masksNextUnknownLine;
    private bool masksEverythingAfter;

    /// <inheritdoc/>
    public void Redact(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        while (!received.IsEmpty && !masksEverythingAfter)
        {
            int taken;

            if (blockRemaining > 0)
            {
                taken = TakeBlock(received, output);
            }
            else if (terminatorRemaining > 0)
            {
                taken = TakeTerminator(received[0], output);
            }
            else
            {
                taken = TakeLine(received, output);
            }

            received = received[taken..];
        }
    }

    /// <inheritdoc/>
    public void ObserveSent(ReadOnlySpan<byte> sent)
    {
        // Before a login nothing can be stored, so the first STORED sent is the login's.
        if (sent.StartsWith("STORED\r\n"u8))
        {
            awaitsLogin = false;
        }
    }

    /// <inheritdoc/>
    public void Flush(ArrayBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (line.Count > 0)
        {
            WriteLine(CollectionsMarshal.AsSpan(line), output);
        }

        line.Clear();
        blockRemaining = 0;
        terminatorRemaining = 0;
    }

    private int TakeBlock(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output)
    {
        var taken = (int)Math.Min(blockRemaining, received.Length);
        blockRemaining -= taken;

        if (!masksBlock)
        {
            output.Write(received[..taken]);
        }

        return taken;
    }

    private int TakeTerminator(byte next, ArrayBufferWriter<byte> output)
    {
        terminator[2 - terminatorRemaining] = next;
        terminatorRemaining--;

        if (terminatorRemaining == 0)
        {
            EndBlock(output);
        }

        return 1;
    }

    // The two bytes after a masked block are the password's when the declared length was short, so they are not copied.
    private void EndBlock(ArrayBufferWriter<byte> output)
    {
        if (!masksBlock)
        {
            output.Write(terminator);
            return;
        }

        output.Write("\r\n"u8);
        masksNextUnknownLine = !terminator.AsSpan().SequenceEqual("\r\n"u8);
    }

    private int TakeLine(ReadOnlySpan<byte> received, ArrayBufferWriter<byte> output)
    {
        var lineFeed = received.IndexOf((byte)'\n');
        var taken = lineFeed < 0 ? received.Length : lineFeed + 1;

        // No line this long is served under the default bounds; hold no more of it and show nothing after it.
        if (line.Count + taken > MemcachedCommandReader.LongRetrievalLineByteCount)
        {
            output.Write(LineBytesRedactor.SecretMask);
            line.Clear();
            masksEverythingAfter = true;
            return taken;
        }

        line.AddRange(received[..taken]);

        if (lineFeed >= 0)
        {
            var held = (ReadOnlySpan<byte>)CollectionsMarshal.AsSpan(line);
            var endingLength = held.EndsWith("\r\n"u8) ? 2 : 1;
            var content = held[..^endingLength];
            var (words, isSecretSet) = WriteLine(content, output);
            output.Write(held[^endingLength..]);
            FollowDataBlock(content, words, isSecretSet, output);
            line.Clear();
        }

        return taken;
    }

    // Writes what may be logged of a line, its ending apart, and says how to follow it.
    private (List<byte[]> Words, bool IsSecretSet) WriteLine(ReadOnlySpan<byte> content, ArrayBufferWriter<byte> output)
    {
        var words = MemcachedCommandLine.SplitAtSpaces(content);
        var isUnknown = words.Count == 0 || !MemcachedCommandLine.IsCommandName(words[0]);
        var isSecretSet = IsSecretSet(words);
        var masksWhole = isUnknown && (awaitsLogin || masksNextUnknownLine);
        masksNextUnknownLine = false;

        if (masksWhole)
        {
            output.Write(LineBytesRedactor.SecretMask);
        }
        else if (isSecretSet)
        {
            WriteWithBytesWordMasked(content, output);
        }
        else
        {
            output.Write(content);
        }

        return (words, isSecretSet);
    }

    private bool IsSecretSet(List<byte[]> words) =>
        words.Count > 0
        && words[0].AsSpan().SequenceEqual("set"u8)
        && (awaitsLogin || (words.Count > 1 && words[1].AsSpan().SequenceEqual("auth"u8)));

    // Copies a set line with its fifth word, the declared length, masked.
    private static void WriteWithBytesWordMasked(ReadOnlySpan<byte> content, ArrayBufferWriter<byte> output)
    {
        var word = 0;

        foreach (var range in content.Split((byte)' '))
        {
            var text = content[range];

            if (range.Start.Value > 0)
            {
                output.Write(" "u8);
            }

            if (!text.IsEmpty)
            {
                word++;
                output.Write(word == 5 ? LineBytesRedactor.SecretMask : text);
            }
        }
    }

    // Takes a data block exactly where the server takes one.
    private void FollowDataBlock(ReadOnlySpan<byte> content, List<byte[]> words, bool isSecretSet, ArrayBufferWriter<byte> output)
    {
        var byteCount = awaitsLogin ? LoginByteCount(words) : StorageByteCount(content);
        masksBlock = isSecretSet;

        if (byteCount is not { } declared)
        {
            masksNextUnknownLine = isSecretSet;
            return;
        }

        blockRemaining = declared;
        terminatorRemaining = 2;

        if (masksBlock)
        {
            output.Write(LineBytesRedactor.SecretMask);
        }
    }

    private long? LoginByteCount(List<byte[]> words) =>
        IsSecretSet(words) && words.Count > 4 && MemcachedNumbers.TryReadUnsigned(words[4], uint.MaxValue, out var byteCount)
            ? (long)byteCount
            : null;

    private static long? StorageByteCount(ReadOnlySpan<byte> content) =>
        MemcachedCommandLine.Read(content).Command is { TakesDataBlock: true } command ? command.ByteCount : null;
}
