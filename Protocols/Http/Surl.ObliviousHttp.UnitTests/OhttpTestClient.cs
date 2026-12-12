using Surl.Cryptography.Hpke;

namespace Surl.ObliviousHttp.UnitTests;

/// <summary>The encapsulating client of RFC 9458 section 4.3, only as far as a test needs it to make a request for the gateway.</summary>
internal static class OhttpTestClient
{
    public static byte[] Header(byte keyId, ushort kemId, ushort kdfId, ushort aeadId) =>
        [keyId, (byte)(kemId >> 8), (byte)kemId, (byte)(kdfId >> 8), (byte)kdfId, (byte)(aeadId >> 8), (byte)aeadId];

    public static byte[] Encapsulate(
        byte[] header, byte[] gatewayPublicKey, byte[] ephemeralPrivateKey, byte[] binaryHttpRequest, out HpkeContext senderContext, out byte[] enc)
    {
        byte[] info = [.. "message/bhttp request"u8, 0, .. header];
        HpkeAead aead = (HpkeAead)((header[5] << 8) | header[6]);
        senderContext = HpkeBaseMode.SetupBaseS(gatewayPublicKey, info, aead, ephemeralPrivateKey, out enc);
        return [.. header, .. enc, .. senderContext.Seal([], binaryHttpRequest)];
    }
}
