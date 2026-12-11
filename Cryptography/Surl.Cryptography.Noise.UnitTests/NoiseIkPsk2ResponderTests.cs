using System.Security.Cryptography;

namespace Surl.Cryptography.Noise;

[TestClass]
public sealed class NoiseIkPsk2ResponderTests
{
    [TestMethod]
    public void Handshake_FixedKeys_BothSidesAgreeOnTransportKeys()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        NoiseIkPsk2Responder responder = NoiseTestSupport.NewResponder();

        NoiseHandshakeResult initiation = initiator.WriteInitiation(NoiseTestSupport.Timestamp);
        NoiseInitiationResult read = responder.ReadInitiation(initiation.Message);
        NoiseHandshakeResult response = read.Respond(NoiseTestSupport.PresharedKey);
        NoiseHandshakeResult finished = initiator.ReadResponse(response.Message);

        Assert.AreEqual(NoiseHandshakeStatus.Succeeded, finished.Status);
        Assert.AreEqual(NoiseIkPsk2Initiator.InitiationLength, initiation.Message.Length);
        Assert.AreEqual(NoiseIkPsk2Initiator.ResponseLength, response.Message.Length);
        CollectionAssert.AreEqual(finished.TransportKeys!.SendKey, response.TransportKeys!.ReceiveKey);
        CollectionAssert.AreEqual(finished.TransportKeys.ReceiveKey, response.TransportKeys.SendKey);
        CollectionAssert.AreNotEqual(finished.TransportKeys.SendKey, finished.TransportKeys.ReceiveKey);
        CollectionAssert.AreEqual(NoiseTestSupport.InitiatorStaticPublic, read.InitiatorStaticPublicKey);
        CollectionAssert.AreEqual(NoiseTestSupport.Timestamp, read.Timestamp);
    }

    [TestMethod]
    public void Handshake_IsRepeatable_WithTheSameKeysAndRandomSource()
    {
        byte[] First() => NoiseTestSupport.NewResponder()
            .ReadInitiation(NoiseTestSupport.NewInitiator().WriteInitiation(NoiseTestSupport.Timestamp).Message)
            .Respond(NoiseTestSupport.PresharedKey).Message;

        CollectionAssert.AreEqual(First(), First());
    }

    [TestMethod]
    public void StaticPublicKey_IsTheX25519PublicKeyOfThePrivateKey_AndACopy()
    {
        NoiseIkPsk2Responder responder = NoiseTestSupport.NewResponder();

        byte[] publicKey = responder.StaticPublicKey;
        publicKey[0] ^= 1;

        CollectionAssert.AreEqual(NoiseTestSupport.ResponderStaticPublic, responder.StaticPublicKey);
    }

    [TestMethod]
    public void ReadInitiation_InitiatorUsedAnotherResponderKey_ReportsStaticKeyNotAuthentic()
    {
        byte[] wrongResponderPublic = NoiseTestSupport.PublicKey(NoiseTestSupport.Pattern(0x77));
        NoiseHandshakeResult initiation = NoiseTestSupport.NewInitiator(responderStaticPublic: wrongResponderPublic)
            .WriteInitiation(NoiseTestSupport.Timestamp);

        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(initiation.Message);

        Assert.AreEqual(NoiseHandshakeStatus.StaticKeyNotAuthentic, read.Status);
        Assert.IsEmpty(read.InitiatorStaticPublicKey);
        Assert.IsEmpty(read.Timestamp);
        Assert.IsEmpty(read.ChainingKey);
        Assert.IsEmpty(read.Hash);
    }

    [TestMethod]
    public void Handshake_ResponderHoldsAnotherPresharedKey_InitiatorReportsResponseNotAuthentic()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        NoiseInitiationResult read = NoiseTestSupport.NewResponder()
            .ReadInitiation(initiator.WriteInitiation(NoiseTestSupport.Timestamp).Message);

        NoiseHandshakeResult response = read.Respond(NoiseTestSupport.Pattern(0x99));
        NoiseHandshakeResult finished = initiator.ReadResponse(response.Message);

        Assert.AreEqual(NoiseHandshakeStatus.Succeeded, response.Status);
        Assert.AreEqual(NoiseHandshakeStatus.ResponseNotAuthentic, finished.Status);
        Assert.IsNull(finished.TransportKeys);
        Assert.IsEmpty(finished.Message);
    }

    [TestMethod]
    [DataRow(0, NoiseHandshakeStatus.StaticKeyNotAuthentic)]
    [DataRow(31, NoiseHandshakeStatus.StaticKeyNotAuthentic)]
    [DataRow(32, NoiseHandshakeStatus.StaticKeyNotAuthentic)]
    [DataRow(79, NoiseHandshakeStatus.StaticKeyNotAuthentic)]
    [DataRow(80, NoiseHandshakeStatus.TimestampNotAuthentic)]
    [DataRow(107, NoiseHandshakeStatus.TimestampNotAuthentic)]
    public void ReadInitiation_OneByteChanged_ReportsWhichPartDidNotAuthenticate(int index, NoiseHandshakeStatus expected)
    {
        byte[] message = NoiseTestSupport.NewInitiator().WriteInitiation(NoiseTestSupport.Timestamp).Message;
        message[index] ^= 0x01;

        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(message);

        Assert.AreEqual(expected, read.Status);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(31)]
    [DataRow(32)]
    [DataRow(47)]
    public void ReadResponse_OneByteChanged_ReportsResponseNotAuthentic(int index)
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        byte[] response = NoiseTestSupport.NewResponder()
            .ReadInitiation(initiator.WriteInitiation(NoiseTestSupport.Timestamp).Message)
            .Respond(NoiseTestSupport.PresharedKey).Message;
        response[index] ^= 0x01;

        NoiseHandshakeResult finished = initiator.ReadResponse(response);

        Assert.AreEqual(NoiseHandshakeStatus.ResponseNotAuthentic, finished.Status);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(107)]
    [DataRow(109)]
    public void ReadInitiation_WrongLength_ReportsWrongLength(int length)
    {
        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(new byte[length]);

        Assert.AreEqual(NoiseHandshakeStatus.WrongLength, read.Status);
    }

    [TestMethod]
    public void ReadInitiation_ZeroEphemeralKey_ReportsDegenerateKey()
    {
        byte[] message = NoiseTestSupport.NewInitiator().WriteInitiation(NoiseTestSupport.Timestamp).Message;
        new byte[32].CopyTo(message, 0);

        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(message);

        Assert.AreEqual(NoiseHandshakeStatus.DegenerateKey, read.Status);
    }

    [TestMethod]
    public void ReadInitiation_ZeroStaticKeyEncryptedCorrectly_ReportsDegenerateKey()
    {
        byte[] responderPublic = NoiseTestSupport.ResponderStaticPublic;
        byte[] ephemeralPublic = NoiseTestSupport.PublicKey(NoiseTestSupport.InitiatorEphemeralPrivate);
        NoiseHandshakeState state = NoiseHandshakeState.Begin(responderPublic);
        state.MixChainingKey(ephemeralPublic);
        state.MixHash(ephemeralPublic);
        byte[] key = state.MixKey(NoiseHandshakeState.DiffieHellman(NoiseTestSupport.InitiatorEphemeralPrivate, responderPublic));
        byte[] encryptedStatic = state.EncryptAndHash(key, NoiseTestSupport.ZeroKey);
        byte[] message = [.. ephemeralPublic, .. encryptedStatic, .. new byte[28]];

        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(message);

        Assert.AreEqual(NoiseHandshakeStatus.DegenerateKey, read.Status);
    }

    [TestMethod]
    public void Constructor_BadArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new NoiseIkPsk2Responder(null!, NoiseTestSupport.ResponderStaticPrivate));
        Assert.ThrowsExactly<ArgumentException>(() => new NoiseIkPsk2Responder(new CryptographicNoiseRandom(), new byte[31]));
    }

    [TestMethod]
    public void Respond_WhenTheInitiationFailed_Throws()
    {
        NoiseInitiationResult failed = NoiseTestSupport.NewResponder().ReadInitiation(new byte[3]);

        Assert.ThrowsExactly<InvalidOperationException>(() => failed.Respond(NoiseTestSupport.PresharedKey));
    }

    [TestMethod]
    public void Respond_CalledTwice_Throws()
    {
        NoiseInitiationResult read = NoiseTestSupport.NewResponder()
            .ReadInitiation(NoiseTestSupport.NewInitiator().WriteInitiation(NoiseTestSupport.Timestamp).Message);
        read.Respond(NoiseTestSupport.PresharedKey);

        Assert.ThrowsExactly<InvalidOperationException>(() => read.Respond(NoiseTestSupport.PresharedKey));
    }

    [TestMethod]
    public void Respond_PresharedKeyOfWrongLength_Throws()
    {
        NoiseInitiationResult read = NoiseTestSupport.NewResponder()
            .ReadInitiation(NoiseTestSupport.NewInitiator().WriteInitiation(NoiseTestSupport.Timestamp).Message);

        Assert.ThrowsExactly<ArgumentException>(() => read.Respond(new byte[16]));
    }

    [TestMethod]
    public void Handshake_NoPresharedKey_ThirtyTwoZeroBytesAgree()
    {
        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator(NoiseTestSupport.ZeroKey);
        NoiseInitiationResult read = NoiseTestSupport.NewResponder()
            .ReadInitiation(initiator.WriteInitiation(NoiseTestSupport.Timestamp).Message);

        NoiseHandshakeResult finished = initiator.ReadResponse(read.Respond(NoiseTestSupport.ZeroKey).Message);

        Assert.AreEqual(NoiseHandshakeStatus.Succeeded, finished.Status);
    }

    [TestMethod]
    public void CryptographicNoiseRandom_Fill_WritesDifferentBytesEachCall()
    {
        CryptographicNoiseRandom random = new();
        byte[] first = new byte[32];
        byte[] second = new byte[32];

        random.Fill(first);
        random.Fill(second);

        CollectionAssert.AreNotEqual(first, second);
        Assert.IsFalse(CryptographicOperations.FixedTimeEquals(first, new byte[32]));
    }
}
