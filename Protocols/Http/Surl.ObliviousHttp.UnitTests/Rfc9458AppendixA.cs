namespace Surl.ObliviousHttp.UnitTests;

/// <summary>
/// RFC 9458 Appendix A, "Complete Example of a Request and Response", copied from the RFC text (downloaded from
/// https://www.rfc-editor.org/rfc/rfc9458.txt on 2026-12-12). Hexadecimal digits are split across lines and spaces as in the RFC.
/// </summary>
internal static class Rfc9458AppendixA
{
    public static readonly byte[] GatewayPrivateKey = Hex.Bytes("3c168975674b2fa8e465970b79c8dcf09f1c741626480bd4c6162fc5b6a98e1a");

    public static readonly byte[] KeyConfiguration = Hex.Bytes(
        "01002031e1f05a740102115220e9af918f738674aec95f54db6e04eb705aae8e" +
        "79815500080001000100010003");

    public static readonly byte[] BinaryHttpRequest = Hex.Bytes("00034745540568747470730b6578616d706c652e636f6d012f");

    public static readonly byte[] EphemeralPrivateKey = Hex.Bytes("bc51d5e930bda26589890ac7032f70ad12e4ecb37abb1b65b1256c9c48999c73");

    public static readonly byte[] EphemeralPublicKey = Hex.Bytes("4b28f881333e7c164ffc499ad9796f877f4e1051ee6d31bad19dec96c208b472");

    public static readonly byte[] Info = Hex.Bytes("6d6573736167652f626874747020726571756573740001002000010001");

    public static readonly byte[] EncapsulatedRequest = Hex.Bytes(
        "010020000100014b28f881333e7c164ffc499ad9796f877f4e1051ee6d31bad1" +
        "9dec96c208b4726374e469135906992e1268c594d2a10c695d858c40a026e796" +
        "5e7d86b83dd440b2c0185204b4d63525");

    public static readonly byte[] BinaryHttpResponse = Hex.Bytes("0140c8");

    public static readonly byte[] ExportedSecret = Hex.Bytes("62d87a6ba569ee81014c2641f52bea36");

    public static readonly byte[] ResponseNonce = Hex.Bytes("c789e7151fcba46158ca84b04464910d");

    public static readonly byte[] EncapsulatedResponse = Hex.Bytes(
        "c789e7151fcba46158ca84b04464910d86f9013e404feea014e7be4a441f234f" +
        "857fbd");
}
