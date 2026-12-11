namespace Surl.Cryptography.Noise;

[TestClass]
public sealed class NoiseIkPsk2InitiatorTests
{
    [TestMethod]
    public void Constructor_BadArguments_Throw()
    {
        FixedNoiseRandom random = new();
        byte[] key = NoiseTestSupport.PresharedKey;

        Assert.ThrowsExactly<ArgumentNullException>(() => new NoiseIkPsk2Initiator(null!, key, key, key));
        Assert.ThrowsExactly<ArgumentException>(() => new NoiseIkPsk2Initiator(random, new byte[1], key, key));
        Assert.ThrowsExactly<ArgumentException>(() => new NoiseIkPsk2Initiator(random, key, new byte[1], key));
        Assert.ThrowsExactly<ArgumentException>(() => new NoiseIkPsk2Initiator(random, key, key, new byte[1]));
    }

    [TestMethod]
    public void StaticPublicKey_IsTheX25519PublicKeyOfThePrivateKey_AndACopy()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();

        byte[] publicKey = initiator.StaticPublicKey;
        publicKey[0] ^= 1;

        CollectionAssert.AreEqual(NoiseTestSupport.InitiatorStaticPublic, initiator.StaticPublicKey);
    }

    [TestMethod]
    public void WriteInitiation_TimestampOfWrongLength_Throws()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();

        Assert.ThrowsExactly<ArgumentException>(() => initiator.WriteInitiation(new byte[11]));
    }

    [TestMethod]
    public void WriteInitiation_ResponderStaticKeyIsZero_ReportsDegenerateKey()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator(responderStaticPublic: NoiseTestSupport.ZeroKey);

        NoiseHandshakeResult initiation = initiator.WriteInitiation(NoiseTestSupport.Timestamp);

        Assert.AreEqual(NoiseHandshakeStatus.DegenerateKey, initiation.Status);
        Assert.IsEmpty(initiation.Message);
        Assert.IsEmpty(initiation.FinalChainingKey);
        Assert.IsEmpty(initiation.FinalHash);
        Assert.ThrowsExactly<InvalidOperationException>(() => initiator.ReadResponse(new byte[48]));
    }

    [TestMethod]
    public void ReadResponse_BeforeWriteInitiation_Throws()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();

        Assert.ThrowsExactly<InvalidOperationException>(() => initiator.ReadResponse(new byte[48]));
    }

    [TestMethod]
    public void ReadResponse_CalledTwice_Throws()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        initiator.WriteInitiation(NoiseTestSupport.Timestamp);
        initiator.ReadResponse(new byte[3]);

        Assert.ThrowsExactly<InvalidOperationException>(() => initiator.ReadResponse(new byte[48]));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(47)]
    [DataRow(49)]
    public void ReadResponse_WrongLength_ReportsWrongLength(int length)
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        initiator.WriteInitiation(NoiseTestSupport.Timestamp);

        NoiseHandshakeResult finished = initiator.ReadResponse(new byte[length]);

        Assert.AreEqual(NoiseHandshakeStatus.WrongLength, finished.Status);
    }

    [TestMethod]
    public void ReadResponse_ZeroEphemeralKey_ReportsDegenerateKey()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        initiator.WriteInitiation(NoiseTestSupport.Timestamp);

        NoiseHandshakeResult finished = initiator.ReadResponse(new byte[48]);

        Assert.AreEqual(NoiseHandshakeStatus.DegenerateKey, finished.Status);
    }

    [TestMethod]
    public void WriteInitiation_CalledAgain_StartsANewHandshake()
    {
        NoiseIkPsk2Initiator initiator = new(
            new FixedNoiseRandom(NoiseTestSupport.InitiatorEphemeralPrivate, NoiseTestSupport.Pattern(0x61)),
            NoiseTestSupport.InitiatorStaticPrivate,
            NoiseTestSupport.ResponderStaticPublic,
            NoiseTestSupport.PresharedKey);
        initiator.WriteInitiation(NoiseTestSupport.Timestamp);
        byte[] second = initiator.WriteInitiation(NoiseTestSupport.Timestamp).Message;
        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(second);

        NoiseHandshakeResult finished = initiator.ReadResponse(read.Respond(NoiseTestSupport.PresharedKey).Message);

        Assert.AreEqual(NoiseHandshakeStatus.Succeeded, finished.Status);
    }
}
