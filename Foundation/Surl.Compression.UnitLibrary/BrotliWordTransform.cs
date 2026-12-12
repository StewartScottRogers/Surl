namespace Surl.Compression;

/// <summary>The elementary transform inside a word transformation (RFC 7932 section 8).</summary>
internal enum BrotliTransformKind
{
    /// <summary>The word as it is.</summary>
    Identity,

    /// <summary>The first character is upper-cased (the RFC's FermentFirst).</summary>
    FermentFirst,

    /// <summary>Every character is upper-cased (the RFC's FermentAll).</summary>
    FermentAll,

    /// <summary>The first bytes are dropped; how many is the transformation's count.</summary>
    OmitFirst,

    /// <summary>The last bytes are dropped; how many is the transformation's count.</summary>
    OmitLast,
}

/// <summary>One word transformation: <c>prefix + transform(word) + suffix</c> (RFC 7932 section 8).</summary>
internal sealed record BrotliWordTransform(byte[] Prefix, BrotliTransformKind Kind, int OmittedBytes, byte[] Suffix)
{
    /// <summary>The transformed word.</summary>
    public byte[] Apply(ReadOnlySpan<byte> word)
    {
        byte[] body = Kind switch
        {
            BrotliTransformKind.OmitFirst => word[Math.Min(OmittedBytes, word.Length)..].ToArray(),
            BrotliTransformKind.OmitLast => word[..Math.Max(word.Length - OmittedBytes, 0)].ToArray(),
            _ => word.ToArray(),
        };

        if (Kind == BrotliTransformKind.FermentFirst)
        {
            Ferment(body, 0);
        }
        else if (Kind == BrotliTransformKind.FermentAll)
        {
            for (int position = 0; position < body.Length;)
            {
                position += Ferment(body, position);
            }
        }

        return [.. Prefix, .. body, .. Suffix];
    }

    /// <summary>The RFC's Ferment: changes the character at <paramref name="position"/> in place and returns how many bytes it spans.</summary>
    private static int Ferment(byte[] word, int position)
    {
        if (word.Length == 0)
        {
            return 1;
        }

        byte lead = word[position];
        if (lead < 192)
        {
            word[position] = lead is >= 97 and <= 122 ? (byte)(lead ^ 32) : lead;
            return 1;
        }

        int changed = lead < 224 ? position + 1 : position + 2;
        if (changed < word.Length)
        {
            word[changed] ^= lead < 224 ? (byte)32 : (byte)5;
        }

        return lead < 224 ? 2 : 3;
    }
}
