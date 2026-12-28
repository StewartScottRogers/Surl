using System.Numerics;
using System.Security.Cryptography;
using Surl.Cryptography.Dsa;

namespace Surl.Protocol.Ssh;

/// <summary>
/// <c>ssh-dss</c> signatures as a test client makes and checks them: r and s in 20 bytes each
/// over SHA-1 (RFC 4253, section 6.6), with the hand-built <see cref="FipsDsa"/> and never the
/// platform's DSA, which on macOS now and then fails (ADR-0235).
/// </summary>
internal static class SshDssTestSignatures
{
    /// <summary>The signature of <paramref name="data"/> by <see cref="SshTestKeys.Dsa1024"/>.</summary>
    public static byte[] Sign(byte[] data)
    {
        var (r, s) = FipsDsa.Sign(DsaPrivateKey.FromParameters(SshTestKeys.Dsa1024.ExportParameters(true)), SHA1.HashData(data));

        return SshDsaHostKey.EncodeSignature(r, s);
    }

    /// <summary>Whether <paramref name="raw"/> is the key's signature of <paramref name="data"/>.</summary>
    public static bool Verifies(DSAParameters publicKey, byte[] data, byte[] raw) =>
        raw.Length == 40
        && FipsDsa.Verify(
            DsaPublicKey.FromParameters(publicKey),
            SHA1.HashData(data),
            new BigInteger(raw.AsSpan(0, 20), isUnsigned: true, isBigEndian: true),
            new BigInteger(raw.AsSpan(20), isUnsigned: true, isBigEndian: true));
}
