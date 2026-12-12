namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class OhttpKeyConfigurationCodecTests
{
    private static OhttpKeyConfiguration Configuration(byte keyId = 1, int suites = 1, int publicKeySize = 32) =>
        new(keyId, 0x0020, new byte[publicKeySize], Enumerable.Range(0, suites).Select(index => new OhttpSymmetricSuite(1, (ushort)index)).ToArray());

    [TestMethod]
    public void WriteCollection_TwoConfigurations_ReadsBackBoth()
    {
        var body = OhttpKeyConfigurationCodec.WriteCollection([Configuration(1, 2), Configuration(9, 1)]);

        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(body, out var read));

        Assert.HasCount(2, read);
        Assert.AreEqual(9, read[1].KeyId);
        Assert.HasCount(2, read[0].Suites);
        Assert.AreEqual(new OhttpSymmetricSuite(1, 1), read[0].Suites[1]);
    }

    [TestMethod]
    public void Write_NoSuite_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => OhttpKeyConfigurationCodec.Write(Configuration(1, 0)));
    }

    [TestMethod]
    public void Write_MoreSuitesThanTheLengthHolds_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => OhttpKeyConfigurationCodec.Write(Configuration(1, 16384)));
    }

    [TestMethod]
    public void Write_LargestSuiteList_Works()
    {
        Assert.HasCount(1 + 2 + 32 + 2 + 65532, OhttpKeyConfigurationCodec.Write(Configuration(1, 16383)));
    }

    [TestMethod]
    public void Write_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OhttpKeyConfigurationCodec.Write(null!));
    }

    [TestMethod]
    public void WriteCollection_NullOrEmpty_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => OhttpKeyConfigurationCodec.WriteCollection(null!));
        Assert.ThrowsExactly<ArgumentException>(() => OhttpKeyConfigurationCodec.WriteCollection([]));
    }

    [TestMethod]
    public void WriteCollection_ConfigurationLongerThanTheLengthPrefixHolds_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => OhttpKeyConfigurationCodec.WriteCollection([Configuration(1, 1, 65540)]));
    }

    [TestMethod]
    public void TryReadCollection_Empty_IsRefused()
    {
        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection([], out var read));
        Assert.IsEmpty(read);
    }

    [TestMethod]
    public void TryReadCollection_OneByte_IsRefused()
    {
        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection([0x00], out _));
    }

    [TestMethod]
    public void TryReadCollection_LengthPastTheEnd_IsRefused()
    {
        var body = OhttpKeyConfigurationCodec.WriteCollection([Configuration()]);

        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection(body[..^1], out _));
    }

    [TestMethod]
    public void TryReadCollection_AnotherKem_IsRefused()
    {
        var body = OhttpKeyConfigurationCodec.WriteCollection([Configuration()]);
        body[4] = 0x10;

        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection(body, out _));
    }

    [TestMethod]
    public void TryReadCollection_ConfigurationTooShortForItsFields_IsRefused()
    {
        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection([0x00, 0x03, 0x01, 0x00, 0x20], out _));
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(0)]
    [DataRow(12)]
    public void TryReadCollection_SuitesLengthNotMatchingTheBytes_IsRefused(int suiteBytes)
    {
        var body = OhttpKeyConfigurationCodec.WriteCollection([Configuration(1, 2)]);
        body[2 + 35] = (byte)(suiteBytes >> 8);
        body[2 + 36] = (byte)suiteBytes;

        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection(body, out _));
    }

    [TestMethod]
    public void TryReadCollection_MoreThanTheMostConfigurations_IsRefused()
    {
        var sixtyFour = Enumerable.Range(0, OhttpKeyConfigurationCodec.MaxConfigurationsRead).Select(_ => Configuration()).ToArray();
        var withOneMore = OhttpKeyConfigurationCodec.WriteCollection([.. sixtyFour, Configuration()]);

        Assert.IsTrue(OhttpKeyConfigurationCodec.TryReadCollection(OhttpKeyConfigurationCodec.WriteCollection(sixtyFour), out var read));
        Assert.HasCount(OhttpKeyConfigurationCodec.MaxConfigurationsRead, read);
        Assert.IsFalse(OhttpKeyConfigurationCodec.TryReadCollection(withOneMore, out _));
    }
}
