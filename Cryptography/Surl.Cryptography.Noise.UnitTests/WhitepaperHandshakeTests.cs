using System.Security.Cryptography;
using System.Text;
using Surl.Cryptography.Blake2s;
using Surl.Cryptography.Curve25519;
using Blake2sHash = Surl.Cryptography.Blake2s.Blake2s;

namespace Surl.Cryptography.Noise;

/// <summary>
/// Runs the handshake and checks every chaining key and hash against the equations of whitepaper sections 5.4.2 and 5.4.3,
/// written out here from HASH, HMAC, X25519 and the BCL's ChaCha20-Poly1305 (an independent AEAD), not from the library's
/// own helpers.
/// </summary>
[TestClass]
public sealed class WhitepaperHandshakeTests
{
    [TestMethod]
    public void Construction_Hash_IsTheChainingKeyWireGuardStartsFrom()
    {
        byte[] initialChainingKey = Blake2sHash.Hash256(Encoding.ASCII.GetBytes("Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s"));

        Assert.AreEqual(
            "60e26daef327efc02ec335e2a025d2d016eb4206f87277f52d38d1988b78cd36",
            Convert.ToHexStringLower(initialChainingKey));
    }

    [TestMethod]
    public void Handshake_FixedKeys_EveryChainingKeyAndHashMatchesTheWhitepaperEquations()
    {
        RequireIndependentAead();
        byte[] spubR = NoiseTestSupport.ResponderStaticPublic;
        byte[] spubI = NoiseTestSupport.InitiatorStaticPublic;
        byte[] epubI = NoiseTestSupport.PublicKey(NoiseTestSupport.InitiatorEphemeralPrivate);
        byte[] epubR = NoiseTestSupport.PublicKey(NoiseTestSupport.ResponderEphemeralPrivate);
        byte[] q = NoiseTestSupport.PresharedKey;

        // 5.4.2: Ci = HASH(CONSTRUCTION); Hi = HASH(Ci || IDENTIFIER); Hi = HASH(Hi || Spub_r).
        byte[] c = Hash(Encoding.ASCII.GetBytes("Noise_IKpsk2_25519_ChaChaPoly_BLAKE2s"));
        byte[] h = Hash(c, Encoding.ASCII.GetBytes("WireGuard v1 zx2c4 Jason@zx2c4.com"));
        h = Hash(h, spubR);

        // Ci = KDF1(Ci, Epub_i); Hi = HASH(Hi || Epub_i).
        c = Kdf(c, epubI, 1)[0];
        h = Hash(h, epubI);

        // (Ci, k) = KDF2(Ci, DH(Epriv_i, Spub_r)); msg.static = AEAD(k, 0, Spub_i, Hi); Hi = HASH(Hi || msg.static).
        byte[][] derived = Kdf(c, DiffieHellman(NoiseTestSupport.InitiatorEphemeralPrivate, spubR), 2);
        c = derived[0];
        byte[] encryptedStatic = Aead(derived[1], spubI, h);
        h = Hash(h, encryptedStatic);

        // (Ci, k) = KDF2(Ci, DH(Spriv_i, Spub_r)); msg.timestamp = AEAD(k, 0, TAI64N(), Hi); Hi = HASH(Hi || msg.timestamp).
        derived = Kdf(c, DiffieHellman(NoiseTestSupport.InitiatorStaticPrivate, spubR), 2);
        c = derived[0];
        byte[] encryptedTimestamp = Aead(derived[1], NoiseTestSupport.Timestamp, h);
        h = Hash(h, encryptedTimestamp);

        NoiseIkPsk2Initiator initiator = NoiseTestSupport.NewInitiator();
        NoiseIkPsk2Responder responder = NoiseTestSupport.NewResponder();
        NoiseHandshakeResult initiation = initiator.WriteInitiation(NoiseTestSupport.Timestamp);
        NoiseInitiationResult read = responder.ReadInitiation(initiation.Message);

        byte[] expectedInitiation = [.. epubI, .. encryptedStatic, .. encryptedTimestamp];
        CollectionAssert.AreEqual(expectedInitiation, initiation.Message);
        CollectionAssert.AreEqual(c, initiation.FinalChainingKey);
        CollectionAssert.AreEqual(h, initiation.FinalHash);
        CollectionAssert.AreEqual(c, read.ChainingKey);
        CollectionAssert.AreEqual(h, read.Hash);
        CollectionAssert.AreEqual(spubI, read.InitiatorStaticPublicKey);
        CollectionAssert.AreEqual(NoiseTestSupport.Timestamp, read.Timestamp);

        // 5.4.3: Cr = Ci; Hr = Hi; Ci = KDF1(Cr, Epub_r); Hr = HASH(Hr || Epub_r).
        c = Kdf(c, epubR, 1)[0];
        h = Hash(h, epubR);

        // Cr = KDF1(Cr, DH(Epriv_r, Epub_i)); Cr = KDF1(Cr, DH(Epriv_r, Spub_i)).
        c = Kdf(c, DiffieHellman(NoiseTestSupport.ResponderEphemeralPrivate, epubI), 1)[0];
        c = Kdf(c, DiffieHellman(NoiseTestSupport.ResponderEphemeralPrivate, spubI), 1)[0];

        // (Cr, tau, k) = KDF3(Cr, Q); Hr = HASH(Hr || tau); msg.empty = AEAD(k, 0, empty, Hr); Hr = HASH(Hr || msg.empty).
        derived = Kdf(c, q, 3);
        c = derived[0];
        h = Hash(h, derived[1]);
        byte[] encryptedNothing = Aead(derived[2], [], h);
        h = Hash(h, encryptedNothing);

        NoiseHandshakeResult response = read.Respond(q);
        NoiseHandshakeResult finished = initiator.ReadResponse(response.Message);

        byte[] expectedResponse = [.. epubR, .. encryptedNothing];
        CollectionAssert.AreEqual(expectedResponse, response.Message);
        CollectionAssert.AreEqual(c, response.FinalChainingKey);
        CollectionAssert.AreEqual(h, response.FinalHash);
        CollectionAssert.AreEqual(c, finished.FinalChainingKey);
        CollectionAssert.AreEqual(h, finished.FinalHash);

        // (Tsend_i = Trecv_r, Trecv_i = Tsend_r) = KDF2(Cr, empty).
        byte[][] transport = Kdf(c, [], 2);
        Assert.AreEqual(NoiseHandshakeStatus.Succeeded, finished.Status);
        CollectionAssert.AreEqual(transport[0], finished.TransportKeys!.SendKey);
        CollectionAssert.AreEqual(transport[1], finished.TransportKeys.ReceiveKey);
        CollectionAssert.AreEqual(transport[0], response.TransportKeys!.ReceiveKey);
        CollectionAssert.AreEqual(transport[1], response.TransportKeys.SendKey);
    }

    [TestMethod]
    public void Response_EncryptedNothing_OpensUnderTheDerivedKey()
    {
        RequireIndependentAead();
        NoiseHandshakeResult initiation = NoiseTestSupport.NewInitiator().WriteInitiation(NoiseTestSupport.Timestamp);
        NoiseInitiationResult read = NoiseTestSupport.NewResponder().ReadInitiation(initiation.Message);
        byte[] epubR = NoiseTestSupport.PublicKey(NoiseTestSupport.ResponderEphemeralPrivate);
        byte[] c = Kdf(read.ChainingKey, epubR, 1)[0];
        byte[] h = Hash(read.Hash, epubR);
        c = Kdf(c, DiffieHellman(NoiseTestSupport.ResponderEphemeralPrivate, NoiseTestSupport.PublicKey(NoiseTestSupport.InitiatorEphemeralPrivate)), 1)[0];
        c = Kdf(c, DiffieHellman(NoiseTestSupport.ResponderEphemeralPrivate, NoiseTestSupport.InitiatorStaticPublic), 1)[0];
        byte[][] derived = Kdf(c, NoiseTestSupport.PresharedKey, 3);
        h = Hash(h, derived[1]);
        byte[] encryptedNothing = read.Respond(NoiseTestSupport.PresharedKey).Message[32..];

        using ChaCha20Poly1305 aead = new(derived[2]);
        byte[] opened = [];
        aead.Decrypt(new byte[12], encryptedNothing.AsSpan(0, 0), encryptedNothing.AsSpan(0, 16), opened, h);

        Assert.AreEqual(16, encryptedNothing.Length);
        Assert.IsEmpty(opened);
    }

    private static void RequireIndependentAead()
    {
        if (!ChaCha20Poly1305.IsSupported)
        {
            Assert.Inconclusive("This platform's ChaCha20Poly1305 is not available to cross-check the library's AEAD.");
        }
    }

    private static byte[] Hash(params byte[][] parts) => Blake2sHash.Hash256([.. parts.SelectMany(part => part)]);

    private static byte[] DiffieHellman(byte[] privateKey, byte[] publicKey)
    {
        byte[] shared = new byte[32];
        X25519.ScalarMultiply(privateKey, publicKey, shared);
        return shared;
    }

    /// <summary>KDFn of section 5.4: tau0 = HMAC(key, input); tau1 = HMAC(tau0, 0x1); taui = HMAC(tau0, tau(i-1) || i).</summary>
    private static byte[][] Kdf(byte[] key, byte[] input, int outputs)
    {
        byte[] tau0 = HmacBlake2s.Compute(key, input);
        List<byte[]> result = [];
        byte[] previous = [];
        for (int index = 1; index <= outputs; index++)
        {
            previous = HmacBlake2s.Compute(tau0, [.. previous, (byte)index]);
            result.Add(previous);
        }

        return [.. result];
    }

    /// <summary>AEAD(key, counter 0, plaintext, additional data) with the BCL's ChaCha20-Poly1305: ciphertext then tag.</summary>
    private static byte[] Aead(byte[] key, byte[] plaintext, byte[] additionalData)
    {
        using ChaCha20Poly1305 aead = new(key);
        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[16];
        aead.Encrypt(new byte[12], plaintext, ciphertext, tag, additionalData);
        return [.. ciphertext, .. tag];
    }
}
