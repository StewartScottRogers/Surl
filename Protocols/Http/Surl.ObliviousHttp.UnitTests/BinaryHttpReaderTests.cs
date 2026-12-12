namespace Surl.ObliviousHttp.UnitTests;

[TestClass]
public sealed class BinaryHttpReaderTests
{
    // Known-length request control data for GET https "" /, and its indeterminate-length twin.
    private const string KnownControl = "00 03474554 056874747073 00 012f";
    private const string IndeterminateControl = "02 03474554 056874747073 00 012f";

    [TestMethod]
    [DataRow("01")]
    [DataRow("03")]
    [DataRow("04")]
    [DataRow("4001")]
    [DataRow("80000004")]
    public void ReadRequest_FramingIndicatorOfARequestOrOutOfRange_IsBad(string hex)
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes(hex + " 03474554 056874747073 00 012f 00 00 00"));

        Assert.AreEqual(BinaryHttpMalformation.BadFramingIndicator, decoding.Malformation);
    }

    [TestMethod]
    public void ReadRequest_NothingAtAll_IsTruncated()
    {
        Assert.AreEqual(BinaryHttpMalformation.Truncated, BinaryHttpReader.ReadRequest([]).Malformation);
    }

    [TestMethod]
    public void ReadRequest_FramingIndicatorInTheNonMinimalForm_IsRead()
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes("4000 03474554 056874747073 00 012f 00 00 00"));

        Assert.AreEqual("GET", decoding.Message!.Method);
    }

    [TestMethod]
    [DataRow("00", "Truncated")]
    [DataRow("00 03474554 05687474", "Truncated")]
    [DataRow("00 03474554 056874747073 00 05", "Truncated")]
    [DataRow("00 00 056874747073 00 012f 00", "InvalidRequestControlData")]
    [DataRow("00 0120 056874747073 00 012f 00", "InvalidRequestControlData")]
    [DataRow("00 03474554 00 00 012f 00", "InvalidRequestControlData")]
    [DataRow("00 03474554 012f 00 012f 00", "InvalidRequestControlData")]
    public void ReadRequest_BadControlData_IsNamed(string hex, string expected)
    {
        Assert.AreEqual(Enum.Parse<BinaryHttpMalformation>(expected), BinaryHttpReader.ReadRequest(Hex.Bytes(hex)).Malformation);
    }

    [TestMethod]
    public void ReadRequest_AuthorityAndPathOfAnyBytes_AreKeptOneCharacterPerByte()
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes("00 03474554 056874747073 0a 6578616d706c653a3830 04 2f3f61e9 00 00 00"));

        Assert.AreEqual("example:80", decoding.Message!.Authority);
        Assert.AreEqual("/?aé", decoding.Message.Path);
    }

    [TestMethod]
    [DataRow(KnownControl, "Truncated")]
    [DataRow(KnownControl + " 00", "None")]
    [DataRow(KnownControl + " 00 00", "None")]
    [DataRow(KnownControl + " 00 00 00", "None")]
    [DataRow(KnownControl + " 00 00 00 00 00 00", "None")]
    [DataRow(KnownControl + " 00 00 00 01", "NonZeroPadding")]
    [DataRow(KnownControl + " 00 00 04 01610162 00 00", "None")]
    [DataRow(KnownControl + " 05 0161", "Truncated")]
    [DataRow(KnownControl + " 03 0161 01", "Truncated")]
    [DataRow(KnownControl + " 02 0161", "Truncated")]
    [DataRow(KnownControl + " 02 05 61", "Truncated")]
    [DataRow(KnownControl + " 03 00 01 61", "EmptyFieldName")]
    [DataRow(KnownControl + " 04 0141 0161", "InvalidFieldName")]
    [DataRow(KnownControl + " 04 0120 0161", "InvalidFieldName")]
    [DataRow(KnownControl + " 04 01e9 0161", "InvalidFieldName")]
    [DataRow(KnownControl + " 03 013a 00", "InvalidFieldName")]
    [DataRow(KnownControl + " 04 0161 010a", "InvalidFieldValue")]
    [DataRow(KnownControl + " 04 0161 010d", "InvalidFieldValue")]
    [DataRow(KnownControl + " 04 0161 0100", "InvalidFieldValue")]
    [DataRow(KnownControl + " 04 0161 0120", "InvalidFieldValue")]
    [DataRow(KnownControl + " 04 0161 0109", "InvalidFieldValue")]
    [DataRow(KnownControl + " 05 0161 02 0961", "InvalidFieldValue")]
    [DataRow(KnownControl + " 05 0161 02 6120", "InvalidFieldValue")]
    [DataRow(KnownControl + " 05 0161 02 6109", "InvalidFieldValue")]
    [DataRow(KnownControl + " 07 0161 04 61206220", "InvalidFieldValue")]
    [DataRow(KnownControl + " 07 0161 04 61206200", "InvalidFieldValue")]
    [DataRow(KnownControl + " 06 0161 03 612062", "None")]
    [DataRow(KnownControl + " 03 0161 00 00 00", "None")]
    [DataRow(KnownControl + " 07 05 3a70617468 00", "ForbiddenPseudoField")]
    [DataRow(KnownControl + " 08 0161 0162 023a78 00", "MisplacedPseudoField")]
    [DataRow(KnownControl + " 08 023a78 00 0161 0162", "None")]
    [DataRow(KnownControl + " 00 00 04 023a7800", "ForbiddenPseudoField")]
    [DataRow(KnownControl + " 00 03 616263 00", "None")]
    [DataRow(KnownControl + " 00 03 6162", "Truncated")]
    [DataRow(KnownControl + " 00 80", "Truncated")]
    [DataRow(KnownControl + " 00 c0000000ffffffff", "TooLarge")]
    [DataRow(KnownControl + " c0000000ffffffff", "Truncated")]
    public void ReadRequest_KnownLength_GivesTheNamedResult(string hex, string expected)
    {
        Assert.AreEqual(Enum.Parse<BinaryHttpMalformation>(expected), BinaryHttpReader.ReadRequest(Hex.Bytes(hex)).Malformation, hex);
    }

    [TestMethod]
    [DataRow(IndeterminateControl, "Truncated")]
    [DataRow(IndeterminateControl + " 00", "None")]
    [DataRow(IndeterminateControl + " 00 00 00", "None")]
    [DataRow(IndeterminateControl + " 01 61 01 62 00", "None")]
    [DataRow(IndeterminateControl + " 01 61", "Truncated")]
    [DataRow(IndeterminateControl + " 01 61 01", "Truncated")]
    [DataRow(IndeterminateControl + " 05 61", "Truncated")]
    [DataRow(IndeterminateControl + " 01 41 01 62 00", "InvalidFieldName")]
    [DataRow(IndeterminateControl + " 00 03 616263 02 6465 00 00", "None")]
    [DataRow(IndeterminateControl + " 00 03 6162", "Truncated")]
    [DataRow(IndeterminateControl + " 00 03 616263", "Truncated")]
    [DataRow(IndeterminateControl + " 00 03 616263 02", "Truncated")]
    [DataRow(IndeterminateControl + " 00 00 01 74 01 76 00", "None")]
    [DataRow(IndeterminateControl + " 00 00 01 74 01 76", "Truncated")]
    [DataRow(IndeterminateControl + " 00 00 00 00 00 00", "None")]
    [DataRow(IndeterminateControl + " 00 00 00 07", "NonZeroPadding")]
    public void ReadRequest_IndeterminateLength_GivesTheNamedResult(string hex, string expected)
    {
        Assert.AreEqual(Enum.Parse<BinaryHttpMalformation>(expected), BinaryHttpReader.ReadRequest(Hex.Bytes(hex)).Malformation, hex);
    }

    [TestMethod]
    public void ReadRequest_IndeterminateChunks_AreJoinedAndTrailersKept()
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes(IndeterminateControl + " 01 61 01 62 00 03 616263 02 6465 00 01 74 01 76 00"));

        var request = decoding.Message!;
        Assert.AreEqual("abcde", System.Text.Encoding.ASCII.GetString(request.Content.Span));
        Assert.AreEqual(new BinaryHttpField("a", "b"), request.Fields[0]);
        Assert.AreEqual(new BinaryHttpField("t", "v"), request.Trailers[0]);
    }

    [TestMethod]
    public void ReadRequest_KnownLengthContentAndTrailers_AreKept()
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 00 03 616263 04 01740176"));

        Assert.AreEqual("abc", System.Text.Encoding.ASCII.GetString(decoding.Message!.Content.Span));
        Assert.AreEqual(new BinaryHttpField("t", "v"), decoding.Message.Trailers[0]);
    }

    [TestMethod]
    public void ReadRequest_ContentLengthOfEightBytesNearTheMaximum_IsTooLargeNotAllocated()
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 00 ffffffffffffffff"));

        Assert.AreEqual(BinaryHttpMalformation.TooLarge, decoding.Malformation);
    }

    [TestMethod]
    public void ReadRequest_FieldSectionLengthBeyondTheMessage_IsTruncatedNotAllocated()
    {
        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " ffffffffffffffff"));

        Assert.AreEqual(BinaryHttpMalformation.Truncated, decoding.Malformation);
    }

    [TestMethod]
    public void ReadRequest_ContentOverTheLimit_IsTooLarge()
    {
        var limits = new BinaryHttpLimits { MaxContentBytes = 4 };

        Assert.AreEqual(BinaryHttpMalformation.TooLarge, BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 00 05 6162636465"), limits).Malformation);
        Assert.AreEqual(BinaryHttpMalformation.None, BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 00 04 61626364"), limits).Malformation);
    }

    [TestMethod]
    public void ReadRequest_ChunksTogetherOverTheLimit_AreTooLarge()
    {
        var limits = new BinaryHttpLimits { MaxContentBytes = 4 };

        var decoding = BinaryHttpReader.ReadRequest(Hex.Bytes(IndeterminateControl + " 00 03 616263 02 6465 00 00"), limits);

        Assert.AreEqual(BinaryHttpMalformation.TooLarge, decoding.Malformation);
    }

    [TestMethod]
    public void ReadRequest_NegativeContentLimit_RefusesAnyContent()
    {
        var limits = new BinaryHttpLimits { MaxContentBytes = -1 };

        Assert.AreEqual(BinaryHttpMalformation.TooLarge, BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 00 01 61"), limits).Malformation);
        Assert.AreEqual(BinaryHttpMalformation.TooLarge, BinaryHttpReader.ReadRequest(Hex.Bytes(IndeterminateControl + " 00 01 61 00"), limits).Malformation);
    }

    [TestMethod]
    public void ReadRequest_MoreFieldLinesThanTheLimit_IsTooLarge()
    {
        var limits = new BinaryHttpLimits { MaxFieldLines = 1 };

        Assert.AreEqual(BinaryHttpMalformation.TooLarge, BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 08 0161 0162 0163 0164"), limits).Malformation);
        Assert.AreEqual(BinaryHttpMalformation.TooLarge, BinaryHttpReader.ReadRequest(Hex.Bytes(IndeterminateControl + " 01 61 01 62 01 63 01 64 00"), limits).Malformation);
        Assert.AreEqual(BinaryHttpMalformation.None, BinaryHttpReader.ReadRequest(Hex.Bytes(KnownControl + " 04 0161 0162"), limits).Malformation);
    }

    [TestMethod]
    public void Limits_Defaults_AreBounded()
    {
        var limits = new BinaryHttpLimits();

        Assert.AreEqual(1000, limits.MaxFieldLines);
        Assert.AreEqual(16 * 1024 * 1024, limits.MaxContentBytes);
    }
}
