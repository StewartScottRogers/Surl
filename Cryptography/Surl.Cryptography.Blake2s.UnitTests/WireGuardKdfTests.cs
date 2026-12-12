namespace Surl.Cryptography.Blake2s;

/// <summary>Checks HMAC and KDF1 to KDF3 against computations spelled out from RFC 2104 and WireGuard whitepaper section 5.4.</summary>
[TestClass]
public sealed class WireGuardKdfTests
{
    private static readonly byte[] Key = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
    private static readonly byte[] Input = "WireGuard KDF input"u8.ToArray();

    // RFC 2104: H((K xor opad) || H((K xor ipad) || m)), K zero-padded (or hashed when longer) to the 64-byte block.
    private static byte[] HmacFromDefinition(byte[] key, byte[] message)
    {
        byte[] block = new byte[64];
        (key.Length > 64 ? Blake2s.Hash256(key) : key).CopyTo(block, 0);
        byte[] inner = Blake2s.Hash256([.. block.Select(value => (byte)(value ^ 0x36)), .. message]);
        return Blake2s.Hash256([.. block.Select(value => (byte)(value ^ 0x5C)), .. inner]);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(32)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(200)]
    public void Compute_AnyKeyLength_MatchesTheRfc2104Definition(int keyLength)
    {
        byte[] key = Enumerable.Range(0, keyLength).Select(value => (byte)(value * 3 + 1)).ToArray();

        CollectionAssert.AreEqual(HmacFromDefinition(key, Input), HmacBlake2s.Compute(key, Input));
    }

    [TestMethod]
    public void Kdf1ToKdf3_MatchTheWhitepaperDefinition()
    {
        // tau0 = HMAC(key, input); tau1 = HMAC(tau0, 0x1); tau2 = HMAC(tau0, tau1 || 0x2); tau3 = HMAC(tau0, tau2 || 0x3).
        byte[] tau0 = HmacFromDefinition(Key, Input);
        byte[] tau1 = HmacFromDefinition(tau0, [1]);
        byte[] tau2 = HmacFromDefinition(tau0, [.. tau1, 2]);
        byte[] tau3 = HmacFromDefinition(tau0, [.. tau2, 3]);

        CollectionAssert.AreEqual(tau1, WireGuardKdf.Kdf1(Key, Input));
        (byte[] two1, byte[] two2) = WireGuardKdf.Kdf2(Key, Input);
        CollectionAssert.AreEqual(tau1, two1);
        CollectionAssert.AreEqual(tau2, two2);
        (byte[] three1, byte[] three2, byte[] three3) = WireGuardKdf.Kdf3(Key, Input);
        CollectionAssert.AreEqual(tau1, three1);
        CollectionAssert.AreEqual(tau2, three2);
        CollectionAssert.AreEqual(tau3, three3);
    }
}
