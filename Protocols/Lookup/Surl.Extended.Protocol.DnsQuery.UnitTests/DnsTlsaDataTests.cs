using static Surl.Extended.Protocol.DnsQuery.DnsTestZones;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>TLSA (RFC 6698 sections 2.1 and 2.2): its wire form, its presentation form and the zone file lines that carry it.</summary>
[TestClass]
public sealed class DnsTlsaDataTests
{
    private const string Digest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";

    [TestMethod]
    public void Add_TlsaLine_IsAnsweredWithTheThreeOctetsThenTheAssociationData()
    {
        var zones = Load(("example.test.zone", Minimal($"_443._tcp.www IN TLSA 3 1 1 {Digest}")));

        var answer = zones.Answer(Question("_443._tcp.www.example.test", DnsRecordType.TLSA)).Answers.Single();

        CollectionAssert.AreEqual(
            new byte[] { 3, 1, 1 }.Concat(Convert.FromHexString(Digest)).ToArray(),
            DnsMessageWriter.WriteRecordData(answer.Data));
        Assert.AreEqual(DnsRecordType.TLSA, answer.Type);
    }

    [TestMethod]
    public void Add_HexSplitByWhiteSpaceAndParenthesesAcrossLines_LoadsTheSameRecord()
    {
        var split = $"_443._tcp.www TLSA ( 3 1 1\n  {Digest[..16]} {Digest[16..40]}\n  {Digest[40..]} )";
        var whole = Load(("example.test.zone", Minimal($"_443._tcp.www TLSA 3 1 1 {Digest}")));

        var zones = Load(("example.test.zone", Minimal(split)));

        Assert.AreEqual(whole.ExportZone("example.test"), zones.ExportZone("example.test"));
    }

    [TestMethod]
    [DataRow("w TLSA 256 1 1 AB")]
    [DataRow("w TLSA 3 256 1 AB")]
    [DataRow("w TLSA 3 1 256 AB")]
    [DataRow("w TLSA 3 1 1 ABC")]
    [DataRow("w TLSA 3 1 1 XY")]
    [DataRow("w TLSA 3 1 1")]
    [DataRow("w TLSA 3 1")]
    [DataRow("w TLSA")]
    [DataRow("w TLSA a 1 1 AB")]
    [DataRow("w TLSA 3 1 1 \"AB\"")]
    public void Add_MalformedTlsaLine_RefusesTheZoneNamingTheLine(string line)
    {
        var message = FaultOf(Minimal(line));

        Assert.AreEqual("line 3: bad RDATA for TLSA", message);
    }

    [TestMethod]
    public void ExportZone_TlsaRecord_WritesTheNamedFormThatReadsBackToTheSameRecord()
    {
        var zones = Load(("example.test.zone", Minimal($"_443._tcp.www TLSA 3 1 1 {Digest}")));

        var text = zones.ExportZone("example.test")!;
        var again = Load(("example.test.zone", text));

        Assert.Contains($"_443._tcp.www.example.test. 60 IN TLSA 3 1 1 {Digest}", text.Split('\n'));
        Assert.AreEqual(text, again.ExportZone("example.test"));
    }

    [TestMethod]
    public void Add_GenericFormOfType52_LoadsAsTheSameRecord()
    {
        var generic = Load(("example.test.zone", Minimal($"w TYPE52 \\# 35 030101{Digest}")));
        var named = Load(("example.test.zone", Minimal($"w TLSA 3 1 1 {Digest}")));

        var answer = generic.Answer(Question("w.example.test", DnsRecordType.TLSA)).Answers.Single();

        Assert.IsInstanceOfType<DnsTlsaData>(answer.Data);
        Assert.AreEqual(named.ExportZone("example.test"), generic.ExportZone("example.test"));
    }

    [TestMethod]
    public void Constructor_NoAssociationData_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new DnsTlsaData(3, 1, 1, []));
    }

    [TestMethod]
    public void Properties_AfterConstruction_HoldTheFields()
    {
        var tlsa = new DnsTlsaData(2, 0, 2, [9]);

        Assert.AreEqual(2, tlsa.Usage);
        Assert.AreEqual(0, tlsa.Selector);
        Assert.AreEqual(2, tlsa.MatchingType);
        CollectionAssert.AreEqual(new byte[] { 9 }, tlsa.AssociationData.ToArray());
    }
}
