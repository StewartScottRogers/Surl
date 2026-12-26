using System.Text;

namespace Surl.Extended.Protocol.Syslog;

[TestClass]
public sealed class SyslogFrameReaderTests
{
    private const string NoStatedEnd = "frame starts with neither a digit nor '<'";
    private const string BadCount = "count is not followed by a space";
    private const string ZeroCount = "count starts with 0";
    private const string NoLineFeed = "connection ended before the line feed";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task ReadAsync_S1FramedByLength_ReadsIt()
    {
        var frames = await ReadFramesAsync("48 " + SpecificationCases.S1);

        AssertFrames(frames, (SpecificationCases.S1, null));
    }

    [TestMethod]
    public async Task ReadAsync_S1EndedByALineFeed_ReadsIt()
    {
        var frames = await ReadFramesAsync(SpecificationCases.S1 + "\n");

        AssertFrames(frames, (SpecificationCases.S1, null));
    }

    [TestMethod]
    public async Task ReadAsync_S5BackToBack_ReadsBothInOrder()
    {
        var frames = await ReadFramesAsync("46 " + SpecificationCases.S5First + "46 " + SpecificationCases.S5Second);

        AssertFrames(frames, (SpecificationCases.S5First, null), (SpecificationCases.S5Second, null));
    }

    [TestMethod]
    [DataRow("48 " + SpecificationCases.S1)]
    [DataRow(SpecificationCases.S1 + "\n")]
    public async Task ReadAsync_S1OneByteAtATime_ReadsIt(string stream)
    {
        var chunks = Encoding.UTF8.GetBytes(stream).Select(value => new[] { value });

        var frames = await ReadFramesAsync(new ScriptedConnection(chunks));

        AssertFrames(frames, (SpecificationCases.S1, null));
    }

    [TestMethod]
    public async Task ReadAsync_FramingChangesFromFrameToFrame_ReadsEach()
    {
        var frames = await ReadFramesAsync("<13>a\r\n5 <13>b<13>c\n4 d\ne\n");

        AssertFrames(frames, ("<13>a\r", null), ("<13>b", null), ("<13>c", null), ("d\ne\n", null));
    }

    [TestMethod]
    public async Task ReadAsync_FrameLongerThanOneRead_ReadsItWhole()
    {
        var long1 = "<13>" + new string('x', 10_000);

        var frames = await ReadFramesAsync($"10004 {long1}{long1}\n", maxMessageBytes: 0);

        AssertFrames(frames, (long1, null), (long1, null));
    }

    [TestMethod]
    [DataRow("hello\nworld", "hello", NoStatedEnd)]
    [DataRow("hello\r\n", "hello\r", NoStatedEnd)]
    [DataRow("0 abc\n", "0 abc", ZeroCount)]
    [DataRow("12x\n", "12x", BadCount)]
    [DataRow("2026-12-25 text\n", "2026-12-25 text", BadCount)]
    [DataRow("7\n", "7", BadCount)]
    public async Task ReadAsync_FrameWithNoStatedEnd_IsReadToTheLineFeedAsMalformed(string stream, string bytes, string reason)
    {
        var frames = await ReadFramesAsync(stream + "");

        Assert.AreEqual(bytes, Encoding.UTF8.GetString(frames[0].Bytes.Span));
        Assert.AreEqual(reason, frames[0].MalformedReason);
    }

    [TestMethod]
    public async Task ReadAsync_AfterAFrameWithNoStatedEnd_TheNextFrameIsRead()
    {
        var frames = await ReadFramesAsync("junk\n3 abc");

        AssertFrames(frames, ("junk", NoStatedEnd), ("abc", null));
    }

    [TestMethod]
    public async Task ReadAsync_EmptyLinesBetweenFrames_PublishNothing()
    {
        var frames = await ReadFramesAsync("\n\n3 abc\n<13>x\n\n");

        AssertFrames(frames, ("abc", null), ("<13>x", null));
    }

    [TestMethod]
    [DataRow("hel", "hel", NoStatedEnd)]
    [DataRow("12x", "12x", BadCount)]
    [DataRow("<13>half", "<13>half", NoLineFeed)]
    [DataRow("48 <13>1", "<13>1", "connection ended after 5 of 48 bytes")]
    public async Task ReadAsync_ConnectionEndsInsideAFrame_KeepsWhatArrivedAsMalformed(string stream, string bytes, string reason)
    {
        foreach (var resets in new[] { false, true })
        {
            var frames = await ReadFramesAsync(new ScriptedConnection([Encoding.UTF8.GetBytes(stream)], resets));

            AssertFrames(frames, (bytes, reason));
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("4")]
    [DataRow("48")]
    [DataRow("48 ")]
    public async Task ReadAsync_ConnectionEndsBeforeAnyByteOfAMessage_GivesNothing(string stream)
    {
        var frames = await ReadFramesAsync(stream + "");

        Assert.IsEmpty(frames);
    }

    [TestMethod]
    public async Task ReadAsync_AfterTheEnd_GivesNothingAndReadsNoMore()
    {
        var connection = new ScriptedConnection([]);
        var reader = new SyslogFrameReader(connection, 100);

        Assert.IsNull(await reader.ReadAsync(TestContext.CancellationToken));
        Assert.IsNull(await reader.ReadAsync(TestContext.CancellationToken));
        Assert.AreEqual(1, connection.ReadCount);
    }

    [TestMethod]
    public async Task ReadAsync_StreamCutAtEveryBytePosition_NeverThrowsAndKeepsWhatArrived()
    {
        var stream = Encoding.UTF8.GetBytes("48 " + SpecificationCases.S1 + SpecificationCases.R1 + "\njunk\n46 " + SpecificationCases.S5First);
        for (var cut = 0; cut <= stream.Length; cut++)
        {
            var frames = await ReadFramesAsync(new ScriptedConnection([stream[..cut]]));
            var split = await ReadFramesAsync(new ScriptedConnection(new[] { stream[..cut], stream[cut..] }.Where(chunk => chunk.Length > 0)));

            Assert.IsLessThanOrEqualTo(4, frames.Count);
            Assert.HasCount(4, split);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(SpecificationCases.S5First), split[3].Bytes.ToArray());
        }
    }

    [TestMethod]
    [DataRow("5 abcde")]
    [DataRow("<abcd\n")]
    [DataRow("abcde\n")]
    [DataRow("3x\n")]
    public async Task ReadAsync_FrameOfExactlyTheLimit_IsRead(string stream)
    {
        var frames = await ReadFramesAsync(stream, maxMessageBytes: 5);

        Assert.HasCount(1, frames);
        Assert.AreNotEqual(SyslogFrameKind.TooLong, frames[0].Kind);
    }

    [TestMethod]
    [DataRow("6 abcdef")]
    [DataRow("6")]
    [DataRow("99999999999999999999999999")]
    [DataRow("<abcde\n")]
    [DataRow("<abcdefgh")]
    [DataRow("abcdef\n")]
    [DataRow("12345x\n")]
    [DataRow("0abcde\n")]
    public async Task ReadAsync_FramePastTheLimit_IsTooLongAndEndsTheStream(string stream)
    {
        var reader = new SyslogFrameReader(new ScriptedConnection([Encoding.UTF8.GetBytes(stream), "3 abc"u8.ToArray()]), 5);

        var frame = await reader.ReadAsync(TestContext.CancellationToken);

        Assert.AreEqual(SyslogFrameKind.TooLong, frame!.Kind);
        Assert.AreEqual(0, frame.Bytes.Length);
        Assert.IsNull(await reader.ReadAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task ReadAsync_CountPastTheLimit_IsRefusedAsSoonAsItsDigitsPassIt()
    {
        var connection = new ScriptedConnection(["1"u8.ToArray(), "0"u8.ToArray(), "0"u8.ToArray()]);

        var frame = await new SyslogFrameReader(connection, 5).ReadAsync(TestContext.CancellationToken);

        Assert.AreEqual(SyslogFrameKind.TooLong, frame!.Kind);
        Assert.AreEqual(2, connection.ReadCount);
    }

    [TestMethod]
    public async Task ReadAsync_NoLimit_RefusesACountPastTheLargestByteArray()
    {
        var frames = await ReadFramesAsync($"{(long)Array.MaxLength + 1} x", maxMessageBytes: 0);

        Assert.AreEqual(SyslogFrameKind.TooLong, frames[0].Kind);
    }

    [TestMethod]
    public async Task ReadAsync_Cancelled_Throws() =>
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await new SyslogFrameReader(new ScriptedConnection([]), 5).ReadAsync(new CancellationToken(true)));

    [TestMethod]
    [DataRow("<13>a\n3 abc\njunk\n12x\n5 ab")]
    [DataRow("12")]
    [DataRow("999 ")]
    public async Task ReadAsync_ConnectionThatAnswersLater_ReadsTheSameFrames(string stream)
    {
        var chunks = Encoding.UTF8.GetBytes(stream).Select(value => new[] { value }).ToArray();

        var atOnce = await ReadFramesAsync(new ScriptedConnection(chunks), maxMessageBytes: 100);
        var later = await ReadFramesAsync(new ScriptedConnection(chunks, answersLater: true), maxMessageBytes: 100);

        AssertFrames(later, atOnce.Select(frame => (Encoding.UTF8.GetString(frame.Bytes.Span), frame.MalformedReason)).ToArray());
    }

    [TestMethod]
    public void Constructor_NoConnectionOrNegativeLimit_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new SyslogFrameReader(null!, 5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SyslogFrameReader(new ScriptedConnection([]), -1));
    }

    private Task<List<SyslogFrame>> ReadFramesAsync(string stream, long maxMessageBytes = 1_048_576) =>
        ReadFramesAsync(new ScriptedConnection([Encoding.UTF8.GetBytes(stream)]), maxMessageBytes);

    private async Task<List<SyslogFrame>> ReadFramesAsync(ScriptedConnection connection, long maxMessageBytes = 1_048_576)
    {
        var reader = new SyslogFrameReader(connection, maxMessageBytes);
        var frames = new List<SyslogFrame>();
        while (await reader.ReadAsync(TestContext.CancellationToken) is { } frame)
        {
            frames.Add(frame);
        }

        return frames;
    }

    private static void AssertFrames(List<SyslogFrame> frames, params (string Bytes, string? Reason)[] expected) =>
        CollectionAssert.AreEqual(
            expected,
            frames.Select(frame => (Encoding.UTF8.GetString(frame.Bytes.Span), frame.MalformedReason)).ToArray());
}
