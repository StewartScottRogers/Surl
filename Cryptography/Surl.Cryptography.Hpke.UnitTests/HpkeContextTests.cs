namespace Surl.Cryptography.Hpke;

[TestClass]
public sealed class HpkeContextTests
{
    public static IEnumerable<Rfc9180Vector> Vectors => Rfc9180Vector.All;

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void TryOpen_EveryRfcEncryption_OpensToThePlaintext(Rfc9180Vector vector)
    {
        foreach ((int sequence, byte[] aad, byte[] ciphertext) in vector.Encryptions)
        {
            HpkeContext context = ReceiverOf(vector);
            context.Sequence = (UInt128)sequence;

            HpkeOpenResult result = context.TryOpen(aad, ciphertext, out byte[] plaintext);

            Assert.AreEqual(HpkeOpenResult.Opened, result, $"sequence {sequence}");
            CollectionAssert.AreEqual(Rfc9180Vector.Plaintext, plaintext);
            Assert.AreEqual((UInt128)(sequence + 1), context.Sequence);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void Seal_EveryRfcEncryption_ReproducesTheCiphertext(Rfc9180Vector vector)
    {
        foreach ((int sequence, byte[] aad, byte[] ciphertext) in vector.Encryptions)
        {
            HpkeContext context = ReceiverOf(vector);
            context.Sequence = (UInt128)sequence;

            byte[] sealedBytes = context.Seal(aad, Rfc9180Vector.Plaintext);

            CollectionAssert.AreEqual(ciphertext, sealedBytes, $"sequence {sequence}");
        }
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void Export_EveryRfcExport_ReproducesTheValue(Rfc9180Vector vector)
    {
        HpkeContext context = ReceiverOf(vector);

        foreach ((byte[] exporterContext, byte[] value) in vector.Exports)
        {
            CollectionAssert.AreEqual(value, context.Export(exporterContext, 32));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void TryOpen_TamperedTag_IsRefusedAndTheSequenceStays(Rfc9180Vector vector)
    {
        HpkeContext context = ReceiverOf(vector);
        byte[] tampered = (byte[])vector.Encryptions[0].Ciphertext.Clone();
        tampered[^1] ^= 1;

        HpkeOpenResult result = context.TryOpen(vector.Encryptions[0].Aad, tampered, out byte[] plaintext);

        Assert.AreEqual(HpkeOpenResult.AuthenticationFailed, result);
        Assert.IsEmpty(plaintext);
        Assert.AreEqual(UInt128.Zero, context.Sequence);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void TryOpen_WrongAad_IsRefused(Rfc9180Vector vector)
    {
        HpkeContext context = ReceiverOf(vector);

        HpkeOpenResult result = context.TryOpen([1], vector.Encryptions[0].Ciphertext, out _);

        Assert.AreEqual(HpkeOpenResult.AuthenticationFailed, result);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void TryOpen_ShorterThanATag_IsRefusedAsTooShort(Rfc9180Vector vector)
    {
        HpkeContext context = ReceiverOf(vector);

        HpkeOpenResult result = context.TryOpen([], new byte[15], out _);

        Assert.AreEqual(HpkeOpenResult.CiphertextTooShort, result);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void SealThenTryOpen_EmptyPlaintextAndLongerAad_RoundTrips(Rfc9180Vector vector)
    {
        HpkeContext sender = ReceiverOf(vector);
        HpkeContext receiver = ReceiverOf(vector);
        byte[] aad = new byte[40];

        byte[] sealedBytes = sender.Seal(aad, []);
        HpkeOpenResult result = receiver.TryOpen(aad, sealedBytes, out byte[] plaintext);

        Assert.AreEqual(HpkeOpenResult.Opened, result);
        Assert.IsEmpty(plaintext);
        Assert.AreEqual(16, sealedBytes.Length);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void SealAndTryOpen_SequenceAtLimit_Throw(Rfc9180Vector vector)
    {
        HpkeContext context = ReceiverOf(vector);
        context.Sequence = HpkeContext.SequenceLimit;

        Assert.ThrowsExactly<InvalidOperationException>(() => context.Seal([], []));
        Assert.ThrowsExactly<InvalidOperationException>(() => context.TryOpen([], new byte[16], out _));
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void Seal_SequenceJustBelowLimit_SucceedsThenRefuses(Rfc9180Vector vector)
    {
        HpkeContext context = ReceiverOf(vector);
        context.Sequence = HpkeContext.SequenceLimit - 1;

        byte[] sealedBytes = context.Seal([], []);

        Assert.AreEqual(16, sealedBytes.Length);
        Assert.ThrowsExactly<InvalidOperationException>(() => context.Seal([], []));
    }

    [TestMethod]
    public void Export_LengthOutOfRange_Throws()
    {
        HpkeContext context = ReceiverOf(Rfc9180Vector.A11);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.Export([], 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.Export([], HpkeContext.MaxExportLength + 1));
        Assert.HasCount(HpkeContext.MaxExportLength, context.Export([], HpkeContext.MaxExportLength));
    }

    private static HpkeContext ReceiverOf(Rfc9180Vector vector) =>
        HpkeBaseMode.SetupBaseR(
            new HpkeKeyPair(vector.Kem, vector.PrivateKeyReceiver), vector.Kdf, vector.Aead, vector.PublicKeyEphemeral, vector.Info);
}
