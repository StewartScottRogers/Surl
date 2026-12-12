namespace Surl.Cryptography.Voprf.UnitTests;

/// <summary>RFC 9497 Appendix A.4.2 (VOPRF, P384-SHA384), byte for byte.</summary>
[TestClass]
public sealed class VoprfP384Sha384VectorTests
{
    private static readonly byte[] SecretKey = TestBytes.FromHex(Rfc9497P384VoprfVectors.SecretKey);

    private static readonly byte[] PublicKey = TestBytes.FromHex(Rfc9497P384VoprfVectors.PublicKey);

    private static VoprfP384Sha384 NewSuite() => new(new SeededRandomByteSource([1]));

    [TestMethod]
    public void DeriveKeyPair_Rfc9497SeedAndInfo_GivesTheVectorKeys()
    {
        var result = NewSuite().DeriveKeyPair(
            TestBytes.FromHex(Rfc9497P384VoprfVectors.Seed),
            TestBytes.FromHex(Rfc9497P384VoprfVectors.KeyInfo));

        Assert.IsTrue(result.IsSuccess);
        CollectionAssert.AreEqual(SecretKey, result.Value.SecretKey);
        CollectionAssert.AreEqual(PublicKey, result.Value.PublicKey);
    }

    [TestMethod]
    public void KeyPairFromSecretKey_TheVectorSecretKey_GivesTheVectorPublicKey()
    {
        var result = VoprfP384Sha384.KeyPairFromSecretKey(SecretKey);

        Assert.IsTrue(result.IsSuccess);
        CollectionAssert.AreEqual(SecretKey, result.Value.SecretKey);
        CollectionAssert.AreEqual(PublicKey, result.Value.PublicKey);
    }

    [TestMethod]
    public void KeyPairFromSecretKey_ZeroOrWrongLength_IsInvalidScalar()
    {
        Assert.AreEqual(VoprfStatus.InvalidScalar, VoprfP384Sha384.KeyPairFromSecretKey(new byte[VoprfP384Sha384.ScalarLength]).Status);
        Assert.AreEqual(VoprfStatus.InvalidScalar, VoprfP384Sha384.KeyPairFromSecretKey(new byte[5]).Status);
    }

    [TestMethod]
    public void Vectors_AreThreeAndTheSecondBatchHasTwoElements()
    {
        Assert.HasCount(3, Rfc9497P384VoprfVectors.All);
        Assert.HasCount(2, Rfc9497P384VoprfVectors.All[2].Inputs);
    }

    [TestMethod]
    public void Blind_EveryVectorBlind_GivesTheVectorBlindedElement()
    {
        foreach (var vector in Rfc9497P384VoprfVectors.All)
        {
            for (var index = 0; index < vector.Inputs.Length; index++)
            {
                var result = NewSuite().Blind(TestBytes.FromHex(vector.Inputs[index]), TestBytes.FromHex(vector.Blinds[index]));

                Assert.IsTrue(result.IsSuccess, vector.Name);
                Assert.AreEqual(vector.BlindedElements[index], TestBytes.ToHex(result.Value.BlindedElement), vector.Name);
                Assert.AreEqual(vector.Blinds[index], TestBytes.ToHex(result.Value.Blind), vector.Name);
            }
        }
    }

    [TestMethod]
    public void BlindEvaluate_EveryVector_GivesTheVectorEvaluatedElementsAndProof()
    {
        foreach (var vector in Rfc9497P384VoprfVectors.All)
        {
            var result = NewSuite().BlindEvaluate(
                SecretKey,
                PublicKey,
                TestBytes.ListFromHex(vector.BlindedElements),
                TestBytes.FromHex(vector.ProofRandomScalar));

            Assert.IsTrue(result.IsSuccess, vector.Name);
            CollectionAssert.AreEqual(vector.EvaluationElements, result.Value.EvaluatedElements.Select(TestBytes.ToHex).ToArray(), vector.Name);
            Assert.AreEqual(vector.Proof, TestBytes.ToHex(result.Value.Proof), vector.Name);
        }
    }

    [TestMethod]
    public void VerifyProof_EveryVector_Accepts()
    {
        foreach (var vector in Rfc9497P384VoprfVectors.All)
        {
            var status = NewSuite().VerifyProof(
                PublicKey,
                TestBytes.ListFromHex(vector.BlindedElements),
                TestBytes.ListFromHex(vector.EvaluationElements),
                TestBytes.FromHex(vector.Proof));

            Assert.AreEqual(VoprfStatus.Success, status, vector.Name);
        }
    }

    [TestMethod]
    public void Finalize_SingleElementVectors_GiveTheVectorOutput()
    {
        foreach (var vector in Rfc9497P384VoprfVectors.All.Where(candidate => candidate.Inputs.Length == 1))
        {
            var result = NewSuite().Finalize(
                TestBytes.FromHex(vector.Inputs[0]),
                TestBytes.FromHex(vector.Blinds[0]),
                TestBytes.FromHex(vector.EvaluationElements[0]),
                TestBytes.FromHex(vector.BlindedElements[0]),
                PublicKey,
                TestBytes.FromHex(vector.Proof));

            Assert.IsTrue(result.IsSuccess, vector.Name);
            Assert.AreEqual(vector.Outputs[0], TestBytes.ToHex(result.Value), vector.Name);
        }
    }

    [TestMethod]
    public void ComputeOutput_EveryElementOfEveryVector_GivesTheVectorOutput()
    {
        foreach (var vector in Rfc9497P384VoprfVectors.All)
        {
            for (var index = 0; index < vector.Inputs.Length; index++)
            {
                var result = NewSuite().ComputeOutput(
                    TestBytes.FromHex(vector.Inputs[index]),
                    TestBytes.FromHex(vector.Blinds[index]),
                    TestBytes.FromHex(vector.EvaluationElements[index]));

                Assert.IsTrue(result.IsSuccess, vector.Name);
                Assert.AreEqual(vector.Outputs[index], TestBytes.ToHex(result.Value), vector.Name);
            }
        }
    }

    [TestMethod]
    public void Evaluate_EveryElementOfEveryVector_GivesTheVectorOutput()
    {
        foreach (var vector in Rfc9497P384VoprfVectors.All)
        {
            for (var index = 0; index < vector.Inputs.Length; index++)
            {
                var result = NewSuite().Evaluate(SecretKey, TestBytes.FromHex(vector.Inputs[index]));

                Assert.IsTrue(result.IsSuccess, vector.Name);
                Assert.AreEqual(vector.Outputs[index], TestBytes.ToHex(result.Value), vector.Name);
            }
        }
    }

    [TestMethod]
    public void WholeFlow_WithSeededRandomness_ClientAndServerAgreeAndRepeat()
    {
        var first = RunFlow();
        var second = RunFlow();

        Assert.AreEqual(first, second);
        Assert.HasCount(4 * VoprfP384Sha384.OutputLength, first);

        static string RunFlow()
        {
            var server = new VoprfP384Sha384(new SeededRandomByteSource([9]));
            var client = new VoprfP384Sha384(new SeededRandomByteSource([8]));
            var keys = server.GenerateKeyPair();
            var input = TestBytes.Ascii("a private input");
            var blinding = client.Blind(input);
            var evaluation = server.BlindEvaluate(keys.SecretKey, keys.PublicKey, [blinding.Value!.BlindedElement]);
            var output = client.Finalize(
                input,
                blinding.Value.Blind,
                evaluation.Value!.EvaluatedElements[0],
                blinding.Value.BlindedElement,
                keys.PublicKey,
                evaluation.Value.Proof);
            var direct = server.Evaluate(keys.SecretKey, input);

            CollectionAssert.AreEqual(direct.Value, output.Value);
            return TestBytes.ToHex(output.Value!) + TestBytes.ToHex(direct.Value!);
        }
    }

    [TestMethod]
    public void Blind_SeededSource_UsesTheNextScalarOfTheStreamAsTheBlind()
    {
        var stream = new SeededRandomByteSource([5]);
        var expectedBlind = new byte[48];
        stream.Fill(expectedBlind);

        var result = new VoprfP384Sha384(new SeededRandomByteSource([5])).Blind([1, 2, 3]);

        Assert.IsTrue(result.IsSuccess);
        CollectionAssert.AreEqual(expectedBlind, result.Value.Blind);
    }
}
