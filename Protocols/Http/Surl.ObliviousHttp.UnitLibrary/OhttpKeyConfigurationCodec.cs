using System.Buffers.Binary;

namespace Surl.ObliviousHttp;

/// <summary>
/// Writes and reads a key configuration (RFC 9458 section 3.1) and a collection of them, the <c>application/ohttp-keys</c> media
/// type (section 3.2). Reading understands DHKEM(X25519, HKDF-SHA256) only, the one KEM whose public key length (Npk, 32) this
/// library knows; a collection holding a configuration for another KEM is refused as a whole, as section 3.2 has a client discard
/// a collection it cannot decode.
/// </summary>
public static class OhttpKeyConfigurationCodec
{
    /// <summary>The KEM identifier of DHKEM(X25519, HKDF-SHA256), RFC 9180 section 7.1.</summary>
    public const ushort X25519KemId = 0x0020;

    /// <summary>The size in bytes of an X25519 public key (Npk).</summary>
    public const int X25519PublicKeySize = 32;

    /// <summary>The most configurations a collection may hold when read, so a peer cannot make the reader build a long list.</summary>
    public const int MaxConfigurationsRead = 64;

    private const int SuiteSize = 4;

    private const int MaxSuiteBytes = 65532;

    /// <summary>Writes one key configuration.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>Key id, KEM id, public key, suites length and the suites.</returns>
    /// <exception cref="ArgumentException">There is no suite, or the suites do not fit the 16-bit length.</exception>
    public static byte[] Write(OhttpKeyConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        int suiteBytes = configuration.Suites.Count * SuiteSize;
        if (suiteBytes is 0 or > MaxSuiteBytes)
        {
            throw new ArgumentException("A key configuration holds 1 to 16383 symmetric suites.", nameof(configuration));
        }

        byte[] bytes = new byte[1 + 2 + configuration.PublicKey.Length + 2 + suiteBytes];
        bytes[0] = configuration.KeyId;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1), configuration.KemId);
        configuration.PublicKey.CopyTo(bytes, 3);
        int position = 3 + configuration.PublicKey.Length;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(position), (ushort)suiteBytes);
        position += 2;
        foreach (OhttpSymmetricSuite suite in configuration.Suites)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(position), suite.KdfId);
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(position + 2), suite.AeadId);
            position += SuiteSize;
        }

        return bytes;
    }

    /// <summary>Writes an <c>application/ohttp-keys</c> body: each configuration behind a 2-byte length.</summary>
    /// <param name="configurations">One or more configurations.</param>
    /// <returns>The body.</returns>
    /// <exception cref="ArgumentException">There is no configuration, or one is longer than 65535 bytes.</exception>
    public static byte[] WriteCollection(IReadOnlyList<OhttpKeyConfiguration> configurations)
    {
        ArgumentNullException.ThrowIfNull(configurations);
        if (configurations.Count == 0)
        {
            throw new ArgumentException("A key collection holds at least one configuration.", nameof(configurations));
        }

        List<byte> collection = [];
        foreach (OhttpKeyConfiguration configuration in configurations)
        {
            byte[] encoded = Write(configuration);
            if (encoded.Length > ushort.MaxValue)
            {
                throw new ArgumentException("A key configuration is longer than 65535 bytes.", nameof(configurations));
            }

            collection.Add((byte)(encoded.Length >> 8));
            collection.Add((byte)encoded.Length);
            collection.AddRange(encoded);
        }

        return [.. collection];
    }

    /// <summary>Reads an <c>application/ohttp-keys</c> body.</summary>
    /// <param name="collection">The body.</param>
    /// <param name="configurations">Receives the configurations when the body is well formed, else empty.</param>
    /// <returns><see langword="true"/> when every configuration decoded and nothing was left over.</returns>
    public static bool TryReadCollection(ReadOnlySpan<byte> collection, out IReadOnlyList<OhttpKeyConfiguration> configurations)
    {
        List<OhttpKeyConfiguration> read = [];
        configurations = [];
        ReadOnlySpan<byte> rest = collection;
        while (rest.Length > 0)
        {
            if (rest.Length < 2 || read.Count == MaxConfigurationsRead)
            {
                return false;
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(rest);
            if (rest.Length - 2 < length || !TryRead(rest.Slice(2, length), out OhttpKeyConfiguration? configuration))
            {
                return false;
            }

            read.Add(configuration!);
            rest = rest[(2 + length)..];
        }

        configurations = read;
        return read.Count > 0;
    }

    private static bool TryRead(ReadOnlySpan<byte> bytes, out OhttpKeyConfiguration? configuration)
    {
        configuration = null;
        int suitesOffset = 1 + 2 + X25519PublicKeySize;
        if (bytes.Length < suitesOffset + 2 + SuiteSize || BinaryPrimitives.ReadUInt16BigEndian(bytes[1..]) != X25519KemId)
        {
            return false;
        }

        int suiteBytes = BinaryPrimitives.ReadUInt16BigEndian(bytes[suitesOffset..]);
        if (suiteBytes < SuiteSize || suiteBytes % SuiteSize != 0 || bytes.Length != suitesOffset + 2 + suiteBytes)
        {
            return false;
        }

        List<OhttpSymmetricSuite> suites = [];
        for (int position = suitesOffset + 2; position < bytes.Length; position += SuiteSize)
        {
            suites.Add(new OhttpSymmetricSuite(
                BinaryPrimitives.ReadUInt16BigEndian(bytes[position..]), BinaryPrimitives.ReadUInt16BigEndian(bytes[(position + 2)..])));
        }

        configuration = new OhttpKeyConfiguration(bytes[0], X25519KemId, bytes.Slice(3, X25519PublicKeySize).ToArray(), suites);
        return true;
    }
}
