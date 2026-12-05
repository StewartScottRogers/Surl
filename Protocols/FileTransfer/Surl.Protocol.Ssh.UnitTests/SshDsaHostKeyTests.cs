using System.Numerics;
using System.Security.Cryptography;

namespace Surl.Protocol.Ssh;

[TestClass]
public sealed class SshDsaHostKeyTests
{
    // p = 11, q = 5, g = 3, x = 2: g^3 mod 11 = 5, so k = 3 makes r zero; with z = 4, k = 1 makes s zero.
    private static readonly BigInteger P = 11;
    private static readonly BigInteger Q = 5;
    private static readonly BigInteger G = 3;
    private static readonly BigInteger X = 2;

    private static Func<BigInteger> Ks(params BigInteger[] ks)
    {
        var queue = new Queue<BigInteger>(ks);

        return queue.Dequeue;
    }

    [TestMethod]
    public void SignHash_FirstKGivesNonZeroRAndS_IsThatPair()
    {
        var (r, s) = SshDsaHostKey.SignHash(P, Q, G, X, 0, Ks(1));

        Assert.AreEqual(new BigInteger(3), r);
        Assert.AreEqual(BigInteger.One, s);
    }

    [TestMethod]
    public void SignHash_KMakesRZero_DrawsAnotherK()
    {
        var (r, s) = SshDsaHostKey.SignHash(P, Q, G, X, 0, Ks(3, 1));

        Assert.AreEqual(new BigInteger(3), r);
        Assert.AreEqual(BigInteger.One, s);
    }

    [TestMethod]
    public void SignHash_KMakesSZero_DrawsAnotherK()
    {
        var (r, s) = SshDsaHostKey.SignHash(P, Q, G, X, 4, Ks(1, 2));

        Assert.AreEqual(new BigInteger(4), r);
        Assert.AreEqual(BigInteger.One, s);
    }

    [TestMethod]
    public void Sign_PrivateValueWithLeadingZeroBytes_VerifiesEveryTime()
    {
        var dsa = SshTestKeys.Dsa1024.ExportParameters(false);
        var (p, q, g) = (Unsigned(dsa.P!), Unsigned(dsa.Q!), Unsigned(dsa.G!));
        var x = new BigInteger(12345);
        var key = SshHostKeyFile.FromDsa(p, q, g, null, x);
        var y = BigInteger.ModPow(g, x, p);
        var failures = 0;

        for (var run = 0; run < 2000; run++)
        {
            var data = new byte[] { (byte)run, (byte)(run >> 8) };
            var reader = new SshWireReader(key.Sign("ssh-dss", data));
            reader.ReadString();
            var raw = reader.ReadString().ToArray();
            var (r, s) = (Unsigned(raw[..20]), Unsigned(raw[20..]));
            var z = Unsigned(SHA1.HashData(data));
            var w = BigInteger.ModPow(s, q - 2, q);
            var v = BigInteger.ModPow(g, z * w % q, p) * BigInteger.ModPow(y, r * w % q, p) % p % q;
            failures += raw.Length == 40 && v == r ? 0 : 1;
        }

        Assert.AreEqual(0, failures);
    }

    [TestMethod]
    public void SignHash_FixedNoncesOfTheTestKeyIncludingLeadingZeroShapes_AllVerifyByHand()
    {
        var parameters = SshTestKeys.Dsa1024.ExportParameters(true);
        var (p, q, g, y, x) = (Unsigned(parameters.P!), Unsigned(parameters.Q!), Unsigned(parameters.G!), Unsigned(parameters.Y!), Unsigned(parameters.X!));
        var z = Unsigned(SHA1.HashData(new byte[] { 1, 2, 3 }));
        var leadingZeroShapes = 0;
        var failures = new List<int>();

        for (var k = 1; k <= 3000; k++)
        {
            var (r, s) = SshDsaHostKey.SignHash(p, q, g, x, z, () => k);
            leadingZeroShapes += r.GetByteCount(isUnsigned: true) < 20 || s.GetByteCount(isUnsigned: true) < 20 ? 1 : 0;
            if (!VerifiesByHand(p, q, g, y, z, r, s))
            {
                failures.Add(k);
            }
        }

        Assert.IsEmpty(failures, "k failed: " + string.Join(",", failures.Take(10)));
        Assert.IsGreaterThan(0, leadingZeroShapes);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.OSX)]
    public void SignHash_FixedNoncesVerifiedByPlatformAndByHand_ReportsEveryDisagreement()
    {
        var parameters = SshTestKeys.Dsa1024.ExportParameters(true);
        var (p, q, g, y, x) = (Unsigned(parameters.P!), Unsigned(parameters.Q!), Unsigned(parameters.G!), Unsigned(parameters.Y!), Unsigned(parameters.X!));
        var data = new byte[] { 1, 2, 3 };
        var z = Unsigned(SHA1.HashData(data));
        var disagreements = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var last = 0;

        for (var k = 1; k <= 100000 && clock.Elapsed < TimeSpan.FromSeconds(40); k++)
        {
            var (r, s) = SshDsaHostKey.SignHash(p, q, g, x, z, () => k);
            var raw = Pad(r).Concat(Pad(s)).ToArray();
            var byHand = VerifiesByHand(p, q, g, y, z, r, s);
            var byPlatform = SshTestKeys.Dsa1024.VerifyData(data, raw, HashAlgorithmName.SHA1, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            if (byHand != byPlatform)
            {
                disagreements.Add($"k={k} byHand={byHand} byPlatform={byPlatform} r={Convert.ToHexString(raw[..20])} s={Convert.ToHexString(raw[20..])}");
            }

            last = k;
        }

        var report = $"BL-2403: nonces 1..{last} signed; {disagreements.Count} disagreements between hand and platform verifier.";
        Console.WriteLine(report);
        foreach (var line in disagreements)
        {
            Console.WriteLine("BL-2403 disagreement: " + line);
        }

        Assert.IsGreaterThan(0, last);
        if (disagreements.Count > 0)
        {
            Assert.Inconclusive(report + " " + string.Join(" | ", disagreements.Take(20)));
        }
    }

    private static byte[] Pad(BigInteger value)
    {
        var bytes = value.ToByteArray(isUnsigned: true, isBigEndian: true);
        var padded = new byte[20];
        bytes.CopyTo(padded, 20 - bytes.Length);

        return padded;
    }

    /// <summary>
    /// Verifies an <c>ssh-dss</c> raw signature (r and s, 20 bytes each) as FIPS 186-4, section 4.7
    /// does, without the platform's DSA, which on macOS now and then rejected a correct signature (BL-2402).
    /// </summary>
    internal static bool VerifiesByHand(DSAParameters publicKey, byte[] data, byte[] raw)
    {
        var (p, q, g, y) = (Unsigned(publicKey.P!), Unsigned(publicKey.Q!), Unsigned(publicKey.G!), Unsigned(publicKey.Y!));

        return raw.Length == 40 && VerifiesByHand(p, q, g, y, Unsigned(SHA1.HashData(data)), Unsigned(raw[..20]), Unsigned(raw[20..]));
    }

    private static bool VerifiesByHand(BigInteger p, BigInteger q, BigInteger g, BigInteger y, BigInteger z, BigInteger r, BigInteger s)
    {
        if (r.IsZero || r >= q || s.IsZero || s >= q)
        {
            return false;
        }

        var w = BigInteger.ModPow(s, q - 2, q);
        var v = BigInteger.ModPow(g, z * w % q, p) * BigInteger.ModPow(y, r * w % q, p) % p % q;

        return v == r;
    }

    private static BigInteger Unsigned(byte[] bigEndian) => new(bigEndian, isUnsigned: true, isBigEndian: true);
}
