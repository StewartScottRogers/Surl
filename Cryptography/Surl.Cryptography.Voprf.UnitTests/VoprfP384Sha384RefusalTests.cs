using System.Numerics;

namespace Surl.Cryptography.Voprf.UnitTests;

/// <summary>Everything a peer can get wrong comes back as a named <see cref="VoprfStatus" />, never an exception.</summary>
[TestClass]
public sealed class VoprfP384Sha384RefusalTests
{
    private static readonly byte[] SecretKey = TestBytes.FromHex(Rfc9497P384VoprfVectors.SecretKey);

    private static readonly byte[] PublicKey = TestBytes.FromHex(Rfc9497P384VoprfVectors.PublicKey);

    private static readonly Rfc9497Vector Vector = Rfc9497P384VoprfVectors.All[0];

    private static VoprfP384Sha384 NewSuite() => new(new SeededRandomByteSource([1]));

    private static byte[] Hex(string hex) => TestBytes.FromHex(hex);

    private static IReadOnlyList<byte[]> Blinded => [Hex(Vector.BlindedElements[0])];

    private static IReadOnlyList<byte[]> Evaluated => [Hex(Vector.EvaluationElements[0])];

    private static byte[] ElementNotOnTheCurve()
    {
        var encoded = new byte[VoprfP384Sha384.ElementLength];
        encoded[0] = 2;
        IntegerEncoding.WriteBigEndian(P384PointTests.FindXWithoutPoint(), encoded.AsSpan(1));
        return encoded;
    }

    [TestMethod]
    public void Constructor_NullRandomSource_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new VoprfP384Sha384(null!));
    }

    [TestMethod]
    public void VerifyProof_ProofWithOneBitChanged_IsNotVerified()
    {
        var proof = Hex(Vector.Proof);
        proof[^1] ^= 1;

        var status = NewSuite().VerifyProof(PublicKey, Blinded, Evaluated, proof);

        Assert.AreEqual(VoprfStatus.ProofNotVerified, status);
    }

    [TestMethod]
    public void VerifyProof_ChallengeChanged_IsNotVerified()
    {
        var proof = Hex(Vector.Proof);
        proof[47] ^= 1;

        Assert.AreEqual(VoprfStatus.ProofNotVerified, NewSuite().VerifyProof(PublicKey, Blinded, Evaluated, proof));
    }

    [TestMethod]
    public void VerifyProof_OtherPublicKey_IsNotVerified()
    {
        var other = NewSuite().GenerateKeyPair();

        var status = NewSuite().VerifyProof(other.PublicKey, Blinded, Evaluated, Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.ProofNotVerified, status);
    }

    [TestMethod]
    public void VerifyProof_EvaluatedElementFromAnotherKey_IsNotVerified()
    {
        var swapped = Rfc9497P384VoprfVectors.All[1].EvaluationElements;

        var status = NewSuite().VerifyProof(PublicKey, Blinded, [Hex(swapped[0])], Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.ProofNotVerified, status);
    }

    [TestMethod]
    public void VerifyProof_ProofOfTheWrongLength_IsInvalidProof()
    {
        Assert.AreEqual(VoprfStatus.InvalidProof, NewSuite().VerifyProof(PublicKey, Blinded, Evaluated, new byte[95]));
        Assert.AreEqual(VoprfStatus.InvalidProof, NewSuite().VerifyProof(PublicKey, Blinded, Evaluated, []));
    }

    [TestMethod]
    public void VerifyProof_ChallengeScalarNotBelowTheOrder_IsInvalidProof()
    {
        var proof = Hex(Vector.Proof);
        Array.Fill(proof, (byte)0xFF, 0, 48);

        Assert.AreEqual(VoprfStatus.InvalidProof, NewSuite().VerifyProof(PublicKey, Blinded, Evaluated, proof));
    }

    [TestMethod]
    public void VerifyProof_ResponseScalarNotBelowTheOrder_IsInvalidProof()
    {
        var proof = Hex(Vector.Proof);
        Array.Fill(proof, (byte)0xFF, 48, 48);

        Assert.AreEqual(VoprfStatus.InvalidProof, NewSuite().VerifyProof(PublicKey, Blinded, Evaluated, proof));
    }

    [TestMethod]
    public void VerifyProof_PublicKeyNotOnTheCurve_IsInvalidElement()
    {
        var status = NewSuite().VerifyProof(ElementNotOnTheCurve(), Blinded, Evaluated, Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.InvalidElement, status);
    }

    [TestMethod]
    public void VerifyProof_BlindedElementNotOnTheCurve_IsInvalidElement()
    {
        var status = NewSuite().VerifyProof(PublicKey, [ElementNotOnTheCurve()], Evaluated, Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.InvalidElement, status);
    }

    [TestMethod]
    public void VerifyProof_EvaluatedElementNotOnTheCurve_IsInvalidElement()
    {
        var status = NewSuite().VerifyProof(PublicKey, Blinded, [ElementNotOnTheCurve()], Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.InvalidElement, status);
    }

    [TestMethod]
    public void VerifyProof_BothListsInvalid_ReportsTheBlindedListFirst()
    {
        var status = NewSuite().VerifyProof(PublicKey, [[1]], [], Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.InvalidElement, status);
    }

    [TestMethod]
    public void VerifyProof_BatchesOfDifferentLengths_AreInvalidInput()
    {
        var status = NewSuite().VerifyProof(PublicKey, Blinded, [Evaluated[0], Evaluated[0]], Hex(Vector.Proof));

        Assert.AreEqual(VoprfStatus.InvalidInput, status);
    }

    [TestMethod]
    public void VerifyProof_EmptyBatch_IsInvalidInput()
    {
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().VerifyProof(PublicKey, [], Evaluated, Hex(Vector.Proof)));
    }

    [TestMethod]
    public void VerifyProof_NullList_Throws()
    {
        var suite = NewSuite();
        var proof = Hex(Vector.Proof);

        Assert.ThrowsExactly<ArgumentNullException>(() => suite.VerifyProof(PublicKey, null!, Evaluated, proof));
    }

    [TestMethod]
    public void VerifyProof_BatchOver65535Elements_IsInvalidInput()
    {
        var tooMany = new byte[65536][];
        Array.Fill(tooMany, Hex(Vector.BlindedElements[0]));

        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().VerifyProof(PublicKey, tooMany, tooMany, Hex(Vector.Proof)));
    }

    [TestMethod]
    public void VerifyProof_IdentityEncodings_AreInvalidElements()
    {
        Assert.AreEqual(VoprfStatus.InvalidElement, NewSuite().VerifyProof(PublicKey, [new byte[49]], Evaluated, Hex(Vector.Proof)));
        Assert.AreEqual(VoprfStatus.InvalidElement, NewSuite().VerifyProof(PublicKey, [[0]], Evaluated, Hex(Vector.Proof)));
        Assert.AreEqual(VoprfStatus.InvalidElement, NewSuite().VerifyProof(PublicKey, [null!], Evaluated, Hex(Vector.Proof)));
    }

    [TestMethod]
    public void Finalize_ProofThatDoesNotVerify_GivesNoOutputAndTheStatus()
    {
        var proof = Hex(Vector.Proof);
        proof[^1] ^= 1;

        var result = NewSuite().Finalize(Hex(Vector.Inputs[0]), Hex(Vector.Blinds[0]), Evaluated[0], Blinded[0], PublicKey, proof);

        Assert.IsFalse(result.IsSuccess);
        Assert.IsNull(result.Value);
        Assert.AreEqual(VoprfStatus.ProofNotVerified, result.Status);
    }

    [TestMethod]
    public void ComputeOutput_ZeroBlind_IsInvalidScalar()
    {
        var result = NewSuite().ComputeOutput([0], new byte[48], Evaluated[0]);

        Assert.AreEqual(VoprfStatus.InvalidScalar, result.Status);
    }

    [TestMethod]
    public void ComputeOutput_BlindOfTheWrongLength_IsInvalidScalar()
    {
        Assert.AreEqual(VoprfStatus.InvalidScalar, NewSuite().ComputeOutput([0], new byte[47], Evaluated[0]).Status);
    }

    [TestMethod]
    public void ComputeOutput_ElementNotOnTheCurve_IsInvalidElement()
    {
        var result = NewSuite().ComputeOutput([0], Hex(Vector.Blinds[0]), ElementNotOnTheCurve());

        Assert.AreEqual(VoprfStatus.InvalidElement, result.Status);
    }

    [TestMethod]
    public void ComputeOutput_InputOver65535Bytes_IsInvalidInput()
    {
        var result = NewSuite().ComputeOutput(new byte[65536], Hex(Vector.Blinds[0]), Evaluated[0]);

        Assert.AreEqual(VoprfStatus.InvalidInput, result.Status);
    }

    [TestMethod]
    public void ComputeOutput_InputOf65535Bytes_IsAccepted()
    {
        var result = NewSuite().ComputeOutput(new byte[65535], Hex(Vector.Blinds[0]), Evaluated[0]);

        Assert.IsTrue(result.IsSuccess);
    }

    [TestMethod]
    public void Evaluate_ZeroSecretKey_IsInvalidScalar()
    {
        Assert.AreEqual(VoprfStatus.InvalidScalar, NewSuite().Evaluate(new byte[48], [1]).Status);
    }

    [TestMethod]
    public void Evaluate_SecretKeyNotBelowTheOrder_IsInvalidScalar()
    {
        var key = Enumerable.Repeat((byte)0xFF, 48).ToArray();

        Assert.AreEqual(VoprfStatus.InvalidScalar, NewSuite().Evaluate(key, [1]).Status);
    }

    [TestMethod]
    public void Evaluate_InputOver65535Bytes_IsInvalidInput()
    {
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().Evaluate(SecretKey, new byte[65536]).Status);
    }

    [TestMethod]
    public void Blind_ZeroBlind_IsInvalidScalar()
    {
        var result = NewSuite().Blind([1], new byte[48]);

        Assert.AreEqual(VoprfStatus.InvalidScalar, result.Status);
        Assert.IsNull(result.Value);
    }

    [TestMethod]
    public void Blind_BlindNotBelowTheOrder_IsInvalidScalar()
    {
        var blind = P384Scalar.Serialize(P384Curve.GroupOrder);

        Assert.AreEqual(VoprfStatus.InvalidScalar, NewSuite().Blind([1], blind).Status);
    }

    [TestMethod]
    public void Blind_InputOver65535Bytes_IsInvalidInput()
    {
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().Blind(new byte[65536]).Status);
    }

    [TestMethod]
    public void RequireNotIdentity_Identity_IsInvalidInput()
    {
        var result = VoprfP384Sha384.RequireNotIdentity(P384Point.Identity);

        Assert.AreEqual(VoprfStatus.InvalidInput, result.Status);
    }

    [TestMethod]
    public void RequireNotIdentity_Generator_IsAccepted()
    {
        Assert.IsTrue(VoprfP384Sha384.RequireNotIdentity(P384Point.Generator).IsSuccess);
    }

    [TestMethod]
    public void BlindEvaluate_ZeroSecretKey_IsInvalidScalar()
    {
        var result = NewSuite().BlindEvaluate(new byte[48], PublicKey, Blinded);

        Assert.AreEqual(VoprfStatus.InvalidScalar, result.Status);
    }

    [TestMethod]
    public void BlindEvaluate_ZeroProofScalar_IsInvalidScalar()
    {
        var result = NewSuite().BlindEvaluate(SecretKey, PublicKey, Blinded, new byte[48]);

        Assert.AreEqual(VoprfStatus.InvalidScalar, result.Status);
    }

    [TestMethod]
    public void BlindEvaluate_EmptyBatch_IsInvalidInput()
    {
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().BlindEvaluate(SecretKey, PublicKey, []).Status);
    }

    [TestMethod]
    public void BlindEvaluate_NullBatch_Throws()
    {
        var suite = NewSuite();

        Assert.ThrowsExactly<ArgumentNullException>(() => suite.BlindEvaluate(SecretKey, PublicKey, null!));
    }

    [TestMethod]
    public void BlindEvaluate_BlindedElementNotOnTheCurve_IsInvalidElement()
    {
        var result = NewSuite().BlindEvaluate(SecretKey, PublicKey, [ElementNotOnTheCurve()]);

        Assert.AreEqual(VoprfStatus.InvalidElement, result.Status);
    }

    [TestMethod]
    public void BlindEvaluate_PublicKeyNotOnTheCurve_IsInvalidElement()
    {
        var result = NewSuite().BlindEvaluate(SecretKey, ElementNotOnTheCurve(), Blinded);

        Assert.AreEqual(VoprfStatus.InvalidElement, result.Status);
    }

    [TestMethod]
    public void BlindEvaluate_DrawnProofScalar_GivesAProofTheClientAccepts()
    {
        var suite = NewSuite();

        var result = suite.BlindEvaluate(SecretKey, PublicKey, Blinded);

        Assert.IsTrue(result.IsSuccess);
        Assert.AreEqual(VoprfStatus.Success, suite.VerifyProof(PublicKey, Blinded, result.Value.EvaluatedElements, result.Value.Proof));
    }

    [TestMethod]
    public void DeriveKeyPair_SeedOfTheWrongLength_IsInvalidInput()
    {
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().DeriveKeyPair(new byte[31], []).Status);
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().DeriveKeyPair(new byte[33], []).Status);
    }

    [TestMethod]
    public void DeriveKeyPair_InfoOver65535Bytes_IsInvalidInput()
    {
        Assert.AreEqual(VoprfStatus.InvalidInput, NewSuite().DeriveKeyPair(new byte[32], new byte[65536]).Status);
        Assert.IsTrue(NewSuite().DeriveKeyPair(new byte[32], new byte[65535]).IsSuccess);
    }

    [TestMethod]
    public void DeriveKeyPair_DifferentInfo_GivesDifferentKeys()
    {
        var first = NewSuite().DeriveKeyPair(new byte[32], [1]);
        var second = NewSuite().DeriveKeyPair(new byte[32], [2]);

        CollectionAssert.AreNotEqual(first.Value!.SecretKey, second.Value!.SecretKey);
    }

    [TestMethod]
    public void DeriveKeyPairFrom_OnlyZeroScalars_FailsAfter256Counters()
    {
        var tried = 0;

        var result = VoprfP384Sha384.DeriveKeyPairFrom(_ =>
        {
            tried++;
            return BigInteger.Zero;
        });

        Assert.AreEqual(VoprfStatus.KeyDerivationFailed, result.Status);
        Assert.AreEqual(256, tried);
    }

    [TestMethod]
    public void DeriveKeyPairFrom_ZeroThenNonZero_KeepsTheFirstNonZero()
    {
        var result = VoprfP384Sha384.DeriveKeyPairFrom(counter => counter == 0 ? BigInteger.Zero : new BigInteger(counter + 40));

        Assert.IsTrue(result.IsSuccess);
        CollectionAssert.AreEqual(P384Scalar.Serialize(41), result.Value.SecretKey);
    }

    [TestMethod]
    public void GenerateKeyPair_SeededSource_IsRepeatableAndConsistent()
    {
        var first = new VoprfP384Sha384(new SeededRandomByteSource([3])).GenerateKeyPair();
        var second = new VoprfP384Sha384(new SeededRandomByteSource([3])).GenerateKeyPair();

        CollectionAssert.AreEqual(first.SecretKey, second.SecretKey);
        CollectionAssert.AreEqual(first.PublicKey, second.PublicKey);
        Assert.IsTrue(P384Point.TryDeserialize(first.PublicKey, out var publicPoint));
        Assert.IsTrue(publicPoint.IsOnCurve());
    }

    [TestMethod]
    public void Result_FailureHasNoValueAndSuccessHasNoFailure()
    {
        var failure = VoprfResult<byte[]>.Fail(VoprfStatus.InvalidElement);
        var success = VoprfResult<byte[]>.Ok([1]);

        Assert.IsFalse(failure.IsSuccess);
        Assert.IsNull(failure.Value);
        Assert.IsTrue(success.IsSuccess);
        Assert.AreEqual(VoprfStatus.Success, success.Status);
    }
}
