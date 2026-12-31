namespace Surl.Tls13;

/// <summary>ECHConfig and ECHConfigList, RFC 9849 section 4.</summary>
[TestClass]
public sealed class EchConfigTests
{
    private const string PublicKey = "32fe8c59b3d2d0d612c03b165d9b9665a4700430af7bd5941b41852eaec93304";

    [TestMethod]
    public void Read_FixtureList_ReadsTheConfiguration()
    {
        var configs = EchConfigList.Read(UnitTestFixtures.Read("ech-config-list.bin"));

        Assert.HasCount(1, configs);
        Assert.AreEqual((ushort)0xFE0D, configs[0].Version);
        var contents = configs[0].Contents!;
        Assert.AreEqual((byte)7, contents.ConfigId);
        Assert.AreEqual((ushort)0x0020, contents.KemId);
        CollectionAssert.AreEqual(Convert.FromHexString(PublicKey), contents.PublicKey.ToArray());
        CollectionAssert.AreEqual(new[] { new EchCipherSuite(1, 1), new EchCipherSuite(1, 3) }, contents.CipherSuites.ToArray());
        Assert.AreEqual((byte)64, contents.MaximumNameLength);
        Assert.AreEqual("public.test", contents.PublicName);
        Assert.IsEmpty(contents.Extensions);
    }

    [TestMethod]
    public void Write_FixtureListReadAndRebuiltFromItsContents_GivesTheSameBytes()
    {
        var fixture = UnitTestFixtures.Read("ech-config-list.bin");

        var configs = EchConfigList.Read(fixture);

        CollectionAssert.AreEqual(fixture, EchConfigList.Write(configs));
        CollectionAssert.AreEqual(fixture, EchConfigList.Write([EchConfig.Create(configs[0].Contents!)]));
        CollectionAssert.AreEqual(fixture[2..], configs[0].Encoded.ToArray());
    }

    [TestMethod]
    public void Write_ConfigurationWithAnExtension_RoundTrips()
    {
        var contents = new EchConfigContents(
            9, 0x0020, new byte[] { 1, 2, 3 }, [new EchCipherSuite(1, 1)], 0, "a.test", [new EchConfigExtension(0x1234, new byte[] { 5 })]);

        var read = EchConfigList.Read(EchConfigList.Write([EchConfig.Create(contents)]))[0].Contents!;

        Assert.AreEqual("a.test", read.PublicName);
        Assert.AreEqual((ushort)0x1234, read.Extensions[0].Type);
        CollectionAssert.AreEqual(new byte[] { 5 }, read.Extensions[0].Data.ToArray());
    }

    [TestMethod]
    public void Read_UnknownVersion_KeepsItsBytesAndNoContents()
    {
        var list = Convert.FromHexString("0006" + "FE0A0002AABB");

        var configs = EchConfigList.Read(list);

        Assert.AreEqual((ushort)0xFE0A, configs[0].Version);
        Assert.IsNull(configs[0].Contents);
        CollectionAssert.AreEqual(list, EchConfigList.Write(configs));
    }

    [TestMethod]
    [DataRow("", DisplayName = "no list length")]
    [DataRow("0000", DisplayName = "list under its minimum")]
    [DataRow("0005FE0D000000", DisplayName = "list length overruns")]
    [DataRow("0004FE0A0000FF", DisplayName = "bytes after the list")]
    [DataRow("0004FE0A0001", DisplayName = "configuration length overruns")]
    [DataRow("0004FE0D0000", DisplayName = "empty contents")]
    public void Read_MalformedList_IsDecodeError(string hex)
    {
        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EchConfigList.Read(Convert.FromHexString(hex)));

        Assert.AreEqual(TlsAlert.DecodeError, alert.Alert);
    }

    [TestMethod]
    [DataRow("07" + "0020" + "0000" + "000400010001" + "40" + "0161" + "0000", DisplayName = "empty public key")]
    [DataRow("07" + "0020" + "000101" + "0000" + "40" + "0161" + "0000", DisplayName = "no cipher suites")]
    [DataRow("07" + "0020" + "000101" + "0006000100010001" + "40" + "0161" + "0000", DisplayName = "half a cipher suite")]
    [DataRow("07" + "0020" + "000101" + "000400010001" + "40" + "00" + "0000", DisplayName = "empty public name")]
    [DataRow("07" + "0020" + "000101" + "000400010001" + "40" + "0161" + "0000" + "00", DisplayName = "bytes after the extensions")]
    [DataRow("07" + "0020" + "000101" + "000400010001" + "40" + "0161" + "0003000100", DisplayName = "extension overruns")]
    public void Read_MalformedContents_IsDecodeError(string contents)
    {
        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EchConfigList.Read(ListOf(contents)));

        Assert.AreEqual(TlsAlert.DecodeError, alert.Alert);
    }

    [TestMethod]
    public void Read_RepeatedConfigurationExtension_IsIllegalParameter()
    {
        var list = ListOf("07" + "0020" + "000101" + "000400010001" + "40" + "0161" + "00080001000000010000");

        var alert = Assert.ThrowsExactly<TlsAlertException>(() => EchConfigList.Read(list));

        Assert.AreEqual(TlsAlert.IllegalParameter, alert.Alert);
    }

    private static byte[] ListOf(string contentsHex)
    {
        var contents = Convert.FromHexString(contentsHex);
        return
        [
            0, (byte)(contents.Length + 4), 0xFE, 0x0D, 0, (byte)contents.Length, .. contents,
        ];
    }
}
