namespace Surl.Cryptography.Blake2s;

/// <summary>WireGuard's <c>KDF1</c>, <c>KDF2</c> and <c>KDF3</c> (whitepaper section 5.4), built on <see cref="HmacBlake2s"/>.</summary>
public static class WireGuardKdf
{
    /// <summary>One 32-byte output.</summary>
    public static byte[] Kdf1(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input) => Derive(key, input, 1)[0];

    /// <summary>Two 32-byte outputs.</summary>
    public static (byte[] First, byte[] Second) Kdf2(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input)
    {
        byte[][] outputs = Derive(key, input, 2);
        return (outputs[0], outputs[1]);
    }

    /// <summary>Three 32-byte outputs.</summary>
    public static (byte[] First, byte[] Second, byte[] Third) Kdf3(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input)
    {
        byte[][] outputs = Derive(key, input, 3);
        return (outputs[0], outputs[1], outputs[2]);
    }

    private static byte[][] Derive(ReadOnlySpan<byte> key, ReadOnlySpan<byte> input, int count)
    {
        byte[] pseudorandomKey = HmacBlake2s.Compute(key, input);
        byte[][] outputs = new byte[count][];
        byte[] previous = [];
        for (int index = 0; index < count; index++)
        {
            byte[] message = new byte[previous.Length + 1];
            previous.CopyTo(message, 0);
            message[^1] = (byte)(index + 1);
            previous = HmacBlake2s.Compute(pseudorandomKey, message);
            outputs[index] = previous;
        }

        return outputs;
    }
}
