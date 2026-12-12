namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>RFC 9230 sections 5 and 6.1: the configuration bytes and the key id.</summary>
[TestClass]
public sealed class ObliviousDohConfigsTests
{
    private const string ExpectedContents =
        "0020" + "0001" + "0001" + "0020" + "8520f0098930a754748b7ddcb43ef75a0dbf3a0d26381af4eba4a98eaa9b4e6a";

    [TestMethod]
    public void Write_AnX25519Key_IsTheHandWrittenSection5Layout()
    {
        string expected = "002c" + "0001" + "0028" + ExpectedContents;

        Assert.AreEqual(expected, Convert.ToHexStringLower(ObliviousDohConfigs.Write(ObliviousDohTestClient.TargetPublicKey)));
    }

    [TestMethod]
    public void WriteConfig_AnX25519Key_IsVersionLengthAndContents()
    {
        Assert.AreEqual(
            "0001" + "0028" + ExpectedContents,
            Convert.ToHexStringLower(ObliviousDohConfigs.WriteConfig(ObliviousDohTestClient.TargetPublicKey)));
    }

    [TestMethod]
    public void WriteContents_AnX25519Key_IsKemKdfAeadAndTheKey()
    {
        Assert.AreEqual(ExpectedContents, Convert.ToHexStringLower(ObliviousDohConfigs.WriteContents(ObliviousDohTestClient.TargetPublicKey)));
    }

    [TestMethod]
    public void Write_AKeyOfTheWrongLength_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ObliviousDohConfigs.Write(new byte[31]));
    }

    [TestMethod]
    public void ComputeKeyId_TheContents_IsExpandOfExtractOverOdohKeyId()
    {
        byte[] contents = Convert.FromHexString(ExpectedContents);
        byte[] expected = ObliviousDohTestClient.Expand(ObliviousDohTestClient.Extract([], contents), "odoh key id"u8.ToArray(), 32);

        CollectionAssert.AreEqual(expected, ObliviousDohConfigs.ComputeKeyId(contents));
    }

    [TestMethod]
    public void Constructor_TheTargetKey_PublishesTheConfigsAndKeyIdOfItsPublicKey()
    {
        ObliviousDohTarget target = new(ObliviousDohTestClient.TargetPrivateKey, new CryptographicObliviousDohRandom());

        CollectionAssert.AreEqual(ObliviousDohConfigs.Write(ObliviousDohTestClient.TargetPublicKey), target.Configs);
        CollectionAssert.AreEqual(ObliviousDohConfigs.ComputeKeyId(Convert.FromHexString(ExpectedContents)), target.KeyId);
    }
}
