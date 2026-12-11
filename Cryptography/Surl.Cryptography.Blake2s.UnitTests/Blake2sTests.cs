namespace Surl.Cryptography.Blake2s;

[TestClass]
public sealed class Blake2sTests
{
    // RFC 7693 Appendix E, BLAKE2s self-test: the grand hash over every (output length, input length) pair, unkeyed and keyed.
    private const string Rfc7693AppendixEGrandHash = "6A411F08CE25ADCDFB02ABA641451CEC53C598B24F4FC787FBDC88797F4C1DFE";

    // RFC 7693 Appendix B: BLAKE2s-256("abc").
    private const string Rfc7693AppendixBAbc = "508C5E8C327C14E2E1A72BA34EEB452F37458B209ED63A294D999B4C86675982";

    [TestMethod]
    public void Hash256_Abc_ReproducesRfc7693AppendixB()
    {
        byte[] hash = Blake2s.Hash256("abc"u8);

        Assert.AreEqual(Rfc7693AppendixBAbc, Convert.ToHexString(hash));
    }

    [TestMethod]
    public void SelfTest_GrandHash_ReproducesRfc7693AppendixE()
    {
        Blake2sHasher grand = new(32, []);
        foreach (int hashLength in new[] { 16, 20, 28, 32 })
        {
            foreach (int inputLength in new[] { 0, 3, 64, 65, 255, 1024 })
            {
                byte[] input = SelfTestSequence(inputLength, (uint)inputLength);
                grand.Update(Blake2s.Hash(hashLength, [], input));
                byte[] key = SelfTestSequence(hashLength, (uint)hashLength);
                grand.Update(Blake2s.Hash(hashLength, key, input));
            }
        }

        Assert.AreEqual(Rfc7693AppendixEGrandHash, Convert.ToHexString(grand.Finish()));
    }

    [TestMethod]
    public void Update_AnySplitAcrossBlockBoundaries_AgreesWithOneShot()
    {
        byte[] data = SelfTestSequence(300, 7);
        byte[] key = SelfTestSequence(32, 9);
        foreach (int firstPart in new[] { 0, 1, 63, 64, 65, 128, 129, 299, 300 })
        {
            Blake2sHasher hasher = new(32, key);
            hasher.Update(data.AsSpan(0, firstPart));
            hasher.Update([]);
            hasher.Update(data.AsSpan(firstPart));

            CollectionAssert.AreEqual(Blake2s.Hash(32, key, data), hasher.Finish(), $"split at {firstPart}");
        }
    }

    [TestMethod]
    public void Mac128_IsKeyedBlake2sOfSixteenBytes()
    {
        byte[] key = SelfTestSequence(32, 1);
        byte[] data = SelfTestSequence(100, 2);

        byte[] mac = Blake2s.Mac128(key, data);

        Assert.AreEqual(16, mac.Length);
        CollectionAssert.AreEqual(Blake2s.Hash(16, key, data), mac);
        CollectionAssert.AreNotEqual(Blake2s.Hash(16, [], data), mac);
    }

    [TestMethod]
    public void Constructor_BadHashLengthOrKey_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Blake2sHasher(0, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Blake2sHasher(33, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Blake2sHasher(32, new byte[33]));
    }

    [TestMethod]
    public void UpdateOrFinish_AfterFinish_Throws()
    {
        Blake2sHasher hasher = new(32, []);
        hasher.Finish();

        Assert.ThrowsExactly<InvalidOperationException>(() => hasher.Update([1]));
        Assert.ThrowsExactly<InvalidOperationException>(() => hasher.Finish());
    }

    // RFC 7693 Appendix E, selftest_seq.
    private static byte[] SelfTestSequence(int length, uint seed)
    {
        byte[] output = new byte[length];
        uint a = 0xDEAD4BAD * seed;
        uint b = 1;
        for (int index = 0; index < length; index++)
        {
            uint t = a + b;
            a = b;
            b = t;
            output[index] = (byte)(t >> 24);
        }

        return output;
    }
}
