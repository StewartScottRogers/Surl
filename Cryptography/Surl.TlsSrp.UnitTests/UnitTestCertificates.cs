using System.Security.Cryptography;

namespace Surl.TlsSrp;

/// <summary>
/// Keys and a stand-in chain for the signed suites. The chain is bytes the server only forwards
/// (it never parses a certificate), so each test checks them as bytes.
/// </summary>
internal static class UnitTestCertificates
{
    public static readonly byte[][] Chain = [[0x30, 0x03, 0x02, 0x01, 0x01], [0x30, 0x03, 0x02, 0x01, 0x02]];

    // Generated once, then each use gets its own instance: one key object is not safe to share across the parallel tests.
    private static readonly Lazy<RSAParameters> RsaKey = new(() =>
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportParameters(true);
    });

    private static readonly Lazy<DSAParameters> DsaKey = new(() =>
    {
        using var dsa = DSA.Create(2048);
        return dsa.ExportParameters(true);
    });

    public static RSA Rsa => RSA.Create(RsaKey.Value);

    /// <summary>A 2048-bit DSA key (so q is 256 bits); the BCL has no DSA on macOS.</summary>
    public static DSA Dsa => DSA.Create(DsaKey.Value);

    /// <summary>The 1024-bit key of RFC 6979, appendix A.2.1, imported: macOS's BCL can do that and not generate one.</summary>
    public static DSAParameters Rfc6979Dsa1024 => new()
    {
        P = Convert.FromHexString(
            "86F5CA03DCFEB225063FF830A0C769B9DD9D6153AD91D7CE27F787C43278B447E6533B86B18BED6E8A48B784A14C252C"
            + "5BE0DBF60B86D6385BD2F12FB763ED8873ABFD3F5BA2E0A8C0A59082EAC056935E529DAF7C610467899C77ADEDFC846C"
            + "881870B7B19B2B58F9BE0521A17002E3BDD6B86685EE90B3D9A1B02B782B1779"),
        Q = Convert.FromHexString("996F967F6C8E388D9E28D01E205FBA957A5698B1"),
        G = Convert.FromHexString(
            "07B0F92546150B62514BB771E2A0C0CE387F03BDA6C56B505209FF25FD3C133D89BBCD97E904E09114D9A7DEFDEADFC9"
            + "078EA544D2E401AEECC40BB9FBBF78FD87995A10A1C27CB7789B594BA7EFB5C4326A9FE59A070E136DB77175464ADCA4"
            + "17BE5DCE2F40D10A46A3A3943F26AB7FD9C0398FF8C76EE0A56826A8A88F1DBD"),
        Y = Convert.FromHexString(
            "5DF5E01DED31D0297E274E1691C192FE5868FEF9E19A84776454B100CF16F65392195A38B90523E2542EE61871C0440C"
            + "B87C322FC4B4D2EC5E1E7EC766E1BE8D4CE935437DC11C3C8FD426338933EBFE739CB3465F4D3668C5E473508253B1E6"
            + "82F65CBDC4FAE93C2EA212390E54905A86E2223170B44EAA7DA5DD9FFCFB7F3B"),
        X = Convert.FromHexString("411602CB19A6CCC34494D79D98EF1E7ED5AF25F7"),
    };

    public static TlsSrpServerCertificate RsaCertificate() => new(Chain, Rsa);

    public static TlsSrpServerCertificate DsaCertificate() => new(Chain, Dsa);

    /// <summary>The handshake messages inside one record's fragment: type and body of each.</summary>
    public static List<(TlsHandshakeType Type, byte[] Body)> Messages(byte[] fragment)
    {
        var messages = new List<(TlsHandshakeType, byte[])>();
        for (var offset = 0; offset < fragment.Length;)
        {
            var length = (fragment[offset + 1] << 16) | (fragment[offset + 2] << 8) | fragment[offset + 3];
            messages.Add(((TlsHandshakeType)fragment[offset], fragment[(offset + 4)..(offset + 4 + length)]));
            offset += 4 + length;
        }

        return messages;
    }
}
