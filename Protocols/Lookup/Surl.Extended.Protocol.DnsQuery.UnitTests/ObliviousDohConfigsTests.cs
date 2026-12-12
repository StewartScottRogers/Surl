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
    public void ComputeKeyId_TheContentsOfTheFixedKey_IsTheHandWorkedHexConstant()
    {
        // Worked by hand from RFC 9230 section 6.1 with RFC 5869 over HMAC-SHA256 (a separate PowerShell computation, not this code):
        // Expand(Extract("", ObliviousDoHConfigContents), "odoh key id", 32). The same steps over the whole ObliviousDoHConfig give
        // a41827a0...2183, which is not what the RFC text says.
        Assert.AreEqual(
            "7a677e2d06295a7c0b8c0e985e6ad325b910a73c0200c73d7a93e60cd1eac77e",
            Convert.ToHexStringLower(ObliviousDohConfigs.ComputeKeyId(Convert.FromHexString(ExpectedContents))));
    }

    [TestMethod]
    public void Constructor_TheTargetKey_PublishesTheConfigsAndKeyIdOfItsPublicKey()
    {
        ObliviousDohTarget target = new(ObliviousDohTestClient.TargetPrivateKey, new CryptographicObliviousDohRandom());

        CollectionAssert.AreEqual(ObliviousDohConfigs.Write(ObliviousDohTestClient.TargetPublicKey), target.Configs);
        CollectionAssert.AreEqual(ObliviousDohConfigs.ComputeKeyId(Convert.FromHexString(ExpectedContents)), target.KeyId);
    }
}
