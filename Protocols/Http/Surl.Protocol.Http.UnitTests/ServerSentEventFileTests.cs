using System.Text;

namespace Surl.Protocol.Http;

/// <summary>Reading an event file and writing it back (WHATWG HTML section 9.2.6; ADR-0220 decision 2).</summary>
[TestClass]
public sealed class ServerSentEventFileTests
{
    private const string Sample =
        ": a comment\n\nretry: 1500\n\nid: 1\nevent: add\ndata: 73857293\n\nid: 2\ndata: first\ndata: second\n\n";

    [TestMethod]
    public void Parse_IdEventMultiLineDataRetryAndComment_GivesTheExpectedItems()
    {
        var file = ServerSentEventFile.Parse(Sample);

        Assert.AreEqual(1500, file.RetryMilliseconds);
        Assert.HasCount(3, file.Items);
        Assert.IsTrue(file.Items[0].IsComment);
        Assert.AreEqual("a comment", file.Items[0].Comment);
        Assert.AreEqual("1", file.Items[1].Id);
        Assert.AreEqual("add", file.Items[1].EventType);
        Assert.AreEqual("73857293", file.Items[1].Data);
        Assert.AreEqual("first\nsecond", file.Items[2].Data);
        Assert.IsNull(file.Items[2].EventType);
    }

    [TestMethod]
    public void Parse_EachLineEndingForm_GivesTheSameItems()
    {
        var expected = ServerSentEventFile.Parse(Sample).ToBytes();

        CollectionAssert.AreEqual(expected, ServerSentEventFile.Parse(Sample.Replace("\n", "\r\n", StringComparison.Ordinal)).ToBytes());
        CollectionAssert.AreEqual(expected, ServerSentEventFile.Parse(Sample.Replace("\n", "\r", StringComparison.Ordinal)).ToBytes());
    }

    [TestMethod]
    public void Parse_ALeadingByteOrderMark_IsRemoved()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("data: x\n\n")];

        var file = ServerSentEventFile.Parse(bytes);

        Assert.AreEqual("x", file.Items.Single().Data);
    }

    [TestMethod]
    public void Parse_FieldsWithoutAColonOrWithoutASpace_FollowTheSpecification()
    {
        var file = ServerSentEventFile.Parse("data\n\ndata:no-space\ndata:  two\nunknown: ignored\n\n");

        Assert.AreEqual(string.Empty, file.Items[0].Data);
        Assert.AreEqual("no-space\n two", file.Items[1].Data);
    }

    [TestMethod]
    public void Parse_AnIdWithNulAndAnEmptyId_AreIgnoredAndKeptRespectively()
    {
        var file = ServerSentEventFile.Parse("id: 5\nid: a\0b\ndata: x\n\nid\ndata: y\n\n");

        Assert.AreEqual("5", file.Items[0].Id);
        Assert.AreEqual(string.Empty, file.Items[1].Id);
    }

    [TestMethod]
    public void Parse_ABlockWithNoData_IsNotAnEventAndKeepsOnlyItsComments()
    {
        var file = ServerSentEventFile.Parse("id: 9\nevent: x\n: note\n\n\n\nretry: 5\n\nevent: only\n\n");

        var item = file.Items.Single();
        Assert.IsTrue(item.IsComment);
        Assert.IsNull(item.Id);
        Assert.AreEqual(5, file.RetryMilliseconds);
    }

    [TestMethod]
    public void Parse_TheLastRetry_Wins()
    {
        Assert.AreEqual(3_600_000, ServerSentEventFile.Parse("retry: 1\n\nretry: 3600000\n\n").RetryMilliseconds);
        Assert.IsNull(ServerSentEventFile.Parse(string.Empty).RetryMilliseconds);
    }

    [TestMethod]
    public void Parse_AnEmptyFile_HasNoItems()
    {
        Assert.IsEmpty(ServerSentEventFile.Parse(string.Empty).Items);
    }

    [TestMethod]
    public void Parse_NoBlankLineAfterTheLastBlock_IsRefusedNamingTheCauseNotTheText()
    {
        foreach (var text in new[] { "data: secret-value\n", "data: secret-value", "data: secret-value\r" })
        {
            var exception = Assert.ThrowsExactly<FormatException>(() => ServerSentEventFile.Parse(text));

            StringAssert.Contains(exception.Message, "not followed by a blank line");
            StringAssert.Contains(exception.Message, "line 1");
            Assert.DoesNotContain("secret-value", exception.Message);
        }
    }

    [TestMethod]
    public void Parse_ARetryThatIsNotDigitsOrIsOutOfRange_IsRefused()
    {
        foreach (var value in new[] { "abc", "-1", "", "1.5", "3600001", "99999999" })
        {
            var exception = Assert.ThrowsExactly<FormatException>(() => ServerSentEventFile.Parse($"retry: {value}\n\n"));

            StringAssert.Contains(exception.Message, "retry");
            StringAssert.Contains(exception.Message, "line 1");
        }
    }

    [TestMethod]
    public void Parse_MoreThanTenThousandItems_IsRefusedAndTenThousandIsKept()
    {
        var atLimit = string.Concat(Enumerable.Repeat(": c\n\n", ServerSentEventFile.MaxItems));

        Assert.HasCount(ServerSentEventFile.MaxItems, ServerSentEventFile.Parse(atLimit).Items);
        var exception = Assert.ThrowsExactly<FormatException>(() => ServerSentEventFile.Parse(atLimit + ": c\n\n"));
        StringAssert.Contains(exception.Message, "10000");
    }

    [TestMethod]
    public void Parse_DataPastSixtyFourKiB_IsRefused()
    {
        var exception = Assert.ThrowsExactly<FormatException>(
            () => ServerSentEventFile.Parse("data: " + new string('x', ServerSentEvent.MaxDataBytes + 1) + "\n\n"));

        StringAssert.Contains(exception.Message, "65536");
    }

    [TestMethod]
    public void Parse_AFilePastOneMiB_IsRefusedAndOneMiBItself_IsRead()
    {
        var comment = ": " + new string('x', 1022) + "\n\n";
        var atLimit = string.Concat(Enumerable.Repeat(comment, ServerSentEventFile.MaxFileBytes / comment.Length));
        var padded = atLimit + new string('\n', ServerSentEventFile.MaxFileBytes - atLimit.Length);

        Assert.HasCount(1024 * 1024 / comment.Length, ServerSentEventFile.Parse(padded).Items);
        Assert.ThrowsExactly<FormatException>(() => ServerSentEventFile.Parse(padded + "\n"));
    }

    [TestMethod]
    public void Parse_BytesThatAreNotUtf8_AreRefused()
    {
        var exception = Assert.ThrowsExactly<FormatException>(() => ServerSentEventFile.Parse([0xFF, 0xFE, 0x41]));

        StringAssert.Contains(exception.Message, "UTF-8");
    }

    [TestMethod]
    public void ToBytes_TheSampleFile_IsTheEventStreamTextByteForByte()
    {
        var file = ServerSentEventFile.Parse(Sample);

        var expected = "retry: 1500\n\n: a comment\n\nid: 1\nevent: add\ndata: 73857293\n\nid: 2\ndata: first\ndata: second\n\n";
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected), file.ToBytes());
        Assert.AreEqual("retry: 1500\n\n", file.RetryHeadText());
    }

    [TestMethod]
    public void ToBytes_ReadAndWrittenTwice_IsTheSameBytes()
    {
        var once = ServerSentEventFile.Parse(Sample).ToBytes();

        CollectionAssert.AreEqual(once, ServerSentEventFile.Parse(once).ToBytes());
    }

    [TestMethod]
    public void ToBytes_NoRetry_WritesNoHead()
    {
        var file = new ServerSentEventFile([ServerSentEvent.CreateEvent("x")], null);

        Assert.AreEqual(string.Empty, file.RetryHeadText());
        Assert.AreEqual("data: x\n\n", Encoding.UTF8.GetString(file.ToBytes()));
    }

    [TestMethod]
    public void Constructor_BadArguments_AreRefused()
    {
        var tooMany = Enumerable.Repeat(ServerSentEvent.CreateComment("c"), ServerSentEventFile.MaxItems + 1);

        Assert.ThrowsExactly<ArgumentNullException>(() => new ServerSentEventFile(null!, null));
        Assert.ThrowsExactly<ArgumentException>(() => new ServerSentEventFile(tooMany, null));
        Assert.ThrowsExactly<ArgumentException>(() => new ServerSentEventFile([], -1));
        Assert.ThrowsExactly<ArgumentException>(() => new ServerSentEventFile([], 3_600_001));
        Assert.ThrowsExactly<ArgumentNullException>(() => ServerSentEventFile.Parse((string)null!));
    }
}
