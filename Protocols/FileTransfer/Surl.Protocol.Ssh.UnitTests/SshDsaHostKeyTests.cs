using System.Numerics;

namespace Surl.Protocol.Ssh;

[TestClass]
public sealed class SshDsaHostKeyTests
{
    [TestMethod]
    public void EncodeSignature_ShortRAndS_KeepTheirLeadingZeros()
    {
        var expected = new byte[40];
        expected[19] = 1;
        expected[38] = 1;

        CollectionAssert.AreEqual(expected, SshDsaHostKey.EncodeSignature(BigInteger.One, 256));
    }

    [TestMethod]
    public void Sign_PrivateValueWithLeadingZeroBytes_VerifiesEveryTime()
    {
        var dsa = SshTestKeys.Dsa1024.ExportParameters(false);
        var (p, q, g) = (Unsigned(dsa.P!), Unsigned(dsa.Q!), Unsigned(dsa.G!));
        var x = new BigInteger(12345);
        var key = SshHostKeyFile.FromDsa(p, q, g, null, x);
        var publicKey = dsa;
        publicKey.Y = BigInteger.ModPow(g, x, p).ToByteArray(isUnsigned: true, isBigEndian: true);
        var failures = 0;

        for (var run = 0; run < 2000; run++)
        {
            var data = new byte[] { (byte)run, (byte)(run >> 8) };
            var reader = new SshWireReader(key.Sign("ssh-dss", data));
            reader.ReadString();
            failures += SshDssTestSignatures.Verifies(publicKey, data, reader.ReadString().ToArray()) ? 0 : 1;
        }

        Assert.AreEqual(0, failures);
    }

    private static BigInteger Unsigned(byte[] bigEndian) => new(bigEndian, isUnsigned: true, isBigEndian: true);
}
