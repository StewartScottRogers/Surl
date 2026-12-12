using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>
/// The Oblivious DoH configuration of RFC 9230 sections 5 and 6.1, for the one suite the server offers (section 9's mandatory
/// one, ADR-0222 decision 2): DHKEM(X25519, HKDF-SHA256), HKDF-SHA256, AES-128-GCM, version 0x0001.
/// </summary>
public static class ObliviousDohConfigs
{
    /// <summary>The size of an X25519 public key.</summary>
    public const int PublicKeySize = 32;

    private const ushort Version = 0x0001;

    private const ushort KemId = 0x0020;

    private const ushort KdfId = 0x0001;

    private const ushort AeadId = 0x0001;

    /// <summary>The <c>ObliviousDoHConfigContents</c> (section 5): kem_id, kdf_id, aead_id, then the public key with a two-byte length.</summary>
    /// <param name="publicKey">The X25519 public key, 32 bytes.</param>
    /// <returns>The contents.</returns>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public static byte[] WriteContents(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != PublicKeySize)
        {
            throw new ArgumentException("An X25519 public key is 32 bytes.", nameof(publicKey));
        }

        return [.. UInt16(KemId), .. UInt16(KdfId), .. UInt16(AeadId), .. UInt16(PublicKeySize), .. publicKey];
    }

    /// <summary>One <c>ObliviousDoHConfig</c>: the version, the length of the contents, the contents.</summary>
    /// <param name="publicKey">The X25519 public key, 32 bytes.</param>
    /// <returns>The config.</returns>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public static byte[] WriteConfig(ReadOnlySpan<byte> publicKey)
    {
        byte[] contents = WriteContents(publicKey);
        return [.. UInt16(Version), .. UInt16((ushort)contents.Length), .. contents];
    }

    /// <summary>The <c>ObliviousDoHConfigs</c> a client fetches: the two-byte length of the list, then the one config.</summary>
    /// <param name="publicKey">The X25519 public key, 32 bytes.</param>
    /// <returns>The configs.</returns>
    /// <exception cref="ArgumentException">The key is not 32 bytes.</exception>
    public static byte[] Write(ReadOnlySpan<byte> publicKey)
    {
        byte[] config = WriteConfig(publicKey);
        return [.. UInt16((ushort)config.Length), .. config];
    }

    /// <summary>
    /// The <c>key_id</c> (RFC 9230 section 6.1): <c>Expand(Extract("", config), "odoh key id", Nh)</c> with HKDF-SHA256, where
    /// <c>config</c> is the <c>ObliviousDoHConfigContents</c> (as read from the RFC text; ADR-0222's wording said the whole config).
    /// </summary>
    /// <param name="contents">The serialized contents, from <see cref="WriteContents" />.</param>
    /// <returns>The 32-byte key id.</returns>
    public static byte[] ComputeKeyId(ReadOnlySpan<byte> contents)
    {
        return Hkdf(contents, [], "odoh key id"u8, 32);
    }

    /// <summary>HKDF-SHA256 Extract then Expand in one step.</summary>
    internal static byte[] Hkdf(ReadOnlySpan<byte> inputKeyMaterial, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> info, int length)
    {
        byte[] pseudorandomKey = new byte[32];
        _ = HKDF.Extract(HashAlgorithmName.SHA256, inputKeyMaterial, salt, pseudorandomKey);
        byte[] output = new byte[length];
        HKDF.Expand(HashAlgorithmName.SHA256, pseudorandomKey, output, info);
        return output;
    }

    private static byte[] UInt16(ushort value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
        return bytes;
    }
}
