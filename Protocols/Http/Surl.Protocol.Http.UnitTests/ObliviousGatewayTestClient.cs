using System.Security.Cryptography;
using Surl.Cryptography.Hpke;
using Surl.ObliviousHttp;

namespace Surl.Protocol.Http;

/// <summary>An encapsulating client (RFC 9458 section 4) built from <c>Surl.ObliviousHttp</c> and the HPKE library, for a test to seal a request and open the answer.</summary>
internal sealed class ObliviousGatewayTestClient(OhttpGatewayKey key, long seed = 5)
{
    private static readonly byte[] InfoPrefix = [.. "message/bhttp request"u8, 0];

    private int sealedCount;

    /// <summary>One sealed request and what is needed to open its answer.</summary>
    public sealed record Sealed(byte[] Message, HpkeContext Context, byte[] Enc, HpkeAead Aead);

    public static BinaryHttpRequest Get(string path, string authority = "example.test", params BinaryHttpField[] fields) =>
        new("GET", "https", authority, path, fields, ReadOnlyMemory<byte>.Empty, []);

    public Sealed Seal(BinaryHttpRequest request, HpkeAead aead = HpkeAead.Aes128Gcm) => SealBytes(BinaryHttpWriter.WriteRequest(request, BinaryHttpLengthKind.Known), aead);

    public Sealed SealBytes(byte[] binaryHttp, HpkeAead aead = HpkeAead.Aes128Gcm, byte? keyId = null, ushort kem = 0x0020, ushort kdf = 0x0001, ushort? aeadId = null)
    {
        byte[] header = [keyId ?? key.KeyId, (byte)(kem >> 8), (byte)kem, (byte)(kdf >> 8), (byte)kdf, (byte)((aeadId ?? (ushort)aead) >> 8), (byte)(aeadId ?? (ushort)aead)];
        byte[] ephemeral = new byte[32];
        new SeededOhttpRandom(seed + sealedCount++).NextBytes("client", ephemeral);
        var context = HpkeBaseMode.SetupBaseS(key.PublicKey, [.. InfoPrefix, .. header], aead, ephemeral, out var enc);

        return new Sealed([.. header, .. enc, .. context.Seal([], binaryHttp)], context, enc, aead);
    }

    /// <summary>Opens an encapsulated response (RFC 9458 section 4.4) and reads its known-length Binary HTTP response.</summary>
    public static (int Status, List<BinaryHttpField> Fields, byte[] Content) Open(Sealed request, byte[] encapsulatedResponse)
    {
        int keySize = HpkeAeadCipher.KeySize(request.Aead);
        int nonceSize = Math.Max(HpkeAeadCipher.NonceSize, keySize);
        byte[] secret = request.Context.Export("message/bhttp response"u8, nonceSize);
        byte[] responseNonce = encapsulatedResponse[..nonceSize];
        byte[] prk = HKDF.Extract(HashAlgorithmName.SHA256, secret, [.. request.Enc, .. responseNonce]);
        byte[] aeadKey = HKDF.Expand(HashAlgorithmName.SHA256, prk, keySize, "key"u8.ToArray());
        byte[] aeadNonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, HpkeAeadCipher.NonceSize, "nonce"u8.ToArray());
        var result = HpkeAeadCipher.Open(request.Aead, aeadKey, aeadNonce, [], encapsulatedResponse.AsSpan(nonceSize), out var plaintext);
        Assert.AreEqual(HpkeOpenResult.Opened, result);

        return Read(plaintext);
    }

    private static (int Status, List<BinaryHttpField> Fields, byte[] Content) Read(byte[] message)
    {
        var cursor = 0;
        Assert.AreEqual(1UL, Next(message, ref cursor));
        var status = (int)Next(message, ref cursor);
        var fieldsEnd = cursor + (int)Next(message, ref cursor);
        List<BinaryHttpField> fields = [];
        while (cursor < fieldsEnd)
        {
            var name = Text(message, ref cursor);
            fields.Add(new BinaryHttpField(name, Text(message, ref cursor)));
        }

        var length = (int)Next(message, ref cursor);

        return (status, fields, message[cursor..(cursor + length)]);
    }

    private static string Text(byte[] message, ref int cursor)
    {
        var length = (int)Next(message, ref cursor);
        var text = System.Text.Encoding.Latin1.GetString(message, cursor, length);
        cursor += length;

        return text;
    }

    private static ulong Next(byte[] message, ref int cursor)
    {
        Assert.IsTrue(VariableLengthInteger.TryRead(message.AsSpan(cursor), out var value, out var read));
        cursor += read;

        return value;
    }
}
