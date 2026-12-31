using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Hpke;
using Surl.Tls13;

namespace Surl.Quic;

/// <summary>
/// A QUIC ClientHelloOuter naming public.test that seals a ClientHelloInner naming inner.test, written from RFC 9849
/// sections 5 and 6.1: x25519, TLS_AES_128_GCM_SHA256, ALPN h3, an empty session ID and the client's transport parameters.
/// </summary>
internal sealed class UnitTestEchClientHello
{
    private const ushort EchExtension = 0xFE0D;

    private readonly byte[] random = RandomNumberGenerator.GetBytes(32);
    private readonly byte[] keyShare;
    private readonly byte[] transportParameters;

    /// <summary>
    /// Writes both hellos, sealed to <paramref name="config"/>, for a client whose x25519 key is
    /// <paramref name="publicKey"/> and whose Source Connection ID is <paramref name="sourceConnectionId"/>.
    /// </summary>
    public UnitTestEchClientHello(byte[] publicKey, byte[] sourceConnectionId, EchConfig config)
    {
        keyShare = publicKey;
        transportParameters = new QuicTransportParameters { InitialSourceConnectionId = sourceConnectionId }.ToBytes();
        Inner = Message("inner.test", [1]);
        Outer = Seal(config);
    }

    /// <summary>The ClientHelloOuter handshake message, as sent.</summary>
    public byte[] Outer { get; }

    /// <summary>The ClientHelloInner handshake message a server that opens the offer rebuilds.</summary>
    public byte[] Inner { get; }

    /// <summary>A key and its configuration for public.test.</summary>
    public static EchServerKey ServerKey(byte configId)
    {
        var privateKey = RandomNumberGenerator.GetBytes(HpkeBaseMode.KeySize);
        var config = EchConfig.Create(new EchConfigContents(
            configId, 0x0020, HpkeBaseMode.ComputePublicKey(privateKey), [new EchCipherSuite(1, 1)], 64, "public.test", []));
        return new EchServerKey(config, privateKey);
    }

    private byte[] Seal(EchConfig config)
    {
        // RFC 9849 section 5.1: the encoded inner hello is the body without the handshake header, then padding.
        byte[] encoded = [.. Inner[4..], .. new byte[9]];
        var context = HpkeBaseMode.SetupBaseS(
            new HpkeSuite((HpkeKem)0x0020, (HpkeKdf)1, (HpkeAead)1),
            config.Contents!.PublicKey.Span,
            [.. "tls ech\0"u8, .. config.Encoded.Span],
            RandomNumberGenerator.GetBytes(HpkeBaseMode.KeySize),
            out var enc);
        var aad = OuterMessage(config, enc, new byte[encoded.Length + 16])[4..];
        return OuterMessage(config, enc, context.Seal(aad, encoded));
    }

    private byte[] OuterMessage(EchConfig config, byte[] enc, byte[] payload) =>
        Message(
            "public.test",
            [0, 0, 1, 0, 1, config.Contents!.ConfigId, (byte)(enc.Length >> 8), (byte)enc.Length, .. enc, (byte)(payload.Length >> 8), (byte)payload.Length, .. payload]);

    private byte[] Message(string serverName, byte[] encryptedClientHello)
    {
        var name = Encoding.ASCII.GetBytes(serverName);
        (ushort Type, byte[] Data)[] extensions =
        [
            (0x0000, [0, (byte)(name.Length + 3), 0, 0, (byte)name.Length, .. name]),
            (0x002B, [2, 3, 4]),
            (0x000A, [0, 2, 0, 0x1D]),
            (0x000D, [0, 2, 8, 4]),
            (0x0033, [0, 36, 0, 0x1D, 0, 32, .. keyShare]),
            (0x0010, [0, 3, 2, (byte)'h', (byte)'3']),
            (0x0039, transportParameters),
            (EchExtension, encryptedClientHello),
        ];
        byte[] block =
        [
            .. extensions.SelectMany(extension => (byte[])
                [(byte)(extension.Type >> 8), (byte)extension.Type, (byte)(extension.Data.Length >> 8), (byte)extension.Data.Length, .. extension.Data]),
        ];
        byte[] body = [3, 3, .. random, 0, 0, 2, 0x13, 0x01, 1, 0, (byte)(block.Length >> 8), (byte)block.Length, .. block];
        return [1, 0, (byte)(body.Length >> 8), (byte)body.Length, .. body];
    }
}
