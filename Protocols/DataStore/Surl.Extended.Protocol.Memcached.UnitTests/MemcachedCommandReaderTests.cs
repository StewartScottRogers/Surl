using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// <see cref="MemcachedCommandReader"/> on the shared specification's bytes (M1, M5, M7, R5 to R9)
/// and ADR-0234 decisions 2 and 3.
/// </summary>
[TestClass]
public sealed class MemcachedCommandReaderTests
{
    [TestMethod]
    [DataRow("set greeting 0 0 5\r\nhello\r\n", "greeting", 0u, 0, "hello", DisplayName = "M1")]
    [DataRow("set café 7 60 0\r\n\r\n", "café", 7u, 60, "", DisplayName = "M5")]
    public async Task ReadLineAsync_SpecStorageCommand_GivesTheCommandAndItsData(
        string sent, string key, uint flags, int exptime, string value)
    {
        var reader = Reader(sent);

        var command = await ReadCommandAsync(reader);
        var data = await reader.ReadDataBlockAsync(command.ByteCount, CancellationToken.None);

        Assert.AreEqual(MemcachedVerb.Set, command.Verb);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(key), command.Keys[0]);
        Assert.AreEqual(flags, command.Flags);
        Assert.AreEqual(exptime, command.ExpTime);
        AssertData(data, value);
    }

    [TestMethod]
    public async Task ReadDataBlockAsync_M7ValueHoldingALineFeedAndEnd_ReadsExactlyTheDeclaredBytes()
    {
        var reader = Reader("append greeting 0 0 4\r\n\nEND\r\nget greeting\r\n");

        var command = await ReadCommandAsync(reader);
        var data = await reader.ReadDataBlockAsync(command.ByteCount, CancellationToken.None);
        var next = await ReadCommandAsync(reader);

        Assert.AreEqual(MemcachedVerb.Append, command.Verb);
        AssertData(data, "\nEND");
        Assert.AreEqual(MemcachedVerb.Get, next.Verb);
    }

    [TestMethod]
    public async Task ReadLineAsync_R5KeyOf251Bytes_IsRefusedAsABadCommandLine()
    {
        var reader = Reader($"get {new string('k', 251)}\r\n");

        var outcome = await ReadOutcomeAsync(reader);

        Assert.AreEqual("CLIENT_ERROR bad command line format", outcome.RefusalLine);
        Assert.IsNull(outcome.Command);
    }

    [TestMethod]
    public async Task ReadDataBlockAsync_R6TwoBytesOtherThanCrLf_IsUnterminatedAndReadingGoesOnAfterThem()
    {
        var reader = Reader("set greeting 0 0 5\r\nhelloXXget greeting\r\n");

        var command = await ReadCommandAsync(reader);
        var data = await reader.ReadDataBlockAsync(command.ByteCount, CancellationToken.None);
        var next = await ReadCommandAsync(reader);

        Assert.AreEqual(MemcachedDataBlockReadKind.Unterminated, data.Kind);
        Assert.AreEqual(0, data.Value.Length);
        Assert.AreEqual(MemcachedVerb.Get, next.Verb);
    }

    [TestMethod]
    public async Task ReadDataBlockAsync_CarriageReturnNotFollowedByLineFeed_IsUnterminated()
    {
        var reader = Reader("hello\rX");

        var data = await reader.ReadDataBlockAsync(5, CancellationToken.None);

        Assert.AreEqual(MemcachedDataBlockReadKind.Unterminated, data.Kind);
    }

    [TestMethod]
    public async Task ReadLineAsync_R7UpperCaseName_IsAnErrorAndTheNextCommandIsRead()
    {
        var reader = Reader("GET greeting\r\nget greeting\r\n");

        var first = await ReadOutcomeAsync(reader);
        var second = await ReadCommandAsync(reader);

        Assert.AreEqual("ERROR", first.RefusalLine);
        Assert.AreEqual(MemcachedVerb.Get, second.Verb);
    }

    [TestMethod]
    public async Task ReadLineAsync_R8M1OneByteAtATime_ReadsTheSameCommandAndData()
    {
        var bytes = "set greeting 0 0 5\r\nhello\r\n"u8.ToArray();
        var reader = new MemcachedCommandReader(
            new InMemoryConnection(bytes.Select(single => new ReadOnlyMemory<byte>([single]))),
            ExchangeLimits.Default);

        var command = await ReadCommandAsync(reader);
        var data = await reader.ReadDataBlockAsync(command.ByteCount, CancellationToken.None);

        Assert.AreEqual(MemcachedVerb.Set, command.Verb);
        AssertData(data, "hello");
    }

    [TestMethod]
    public async Task ReadLineAsync_R9LongKeyOnAStorageLine_LeavesItsDataToBeReadAsALine()
    {
        var reader = Reader($"set {new string('k', 251)} 0 0 5\r\nhello\r\n");

        var first = await ReadOutcomeAsync(reader);
        var second = await ReadOutcomeAsync(reader);

        Assert.AreEqual("CLIENT_ERROR bad command line format", first.RefusalLine);
        Assert.AreEqual("ERROR", second.RefusalLine);
    }

    [TestMethod]
    public async Task ReadLineAsync_R2NoReplyStorageAndGetSentTogether_ReadsBothInOrder()
    {
        var reader = Reader("set greeting 0 0 5 noreply\r\nhello\r\nget greeting\r\n");

        var first = await ReadCommandAsync(reader);
        var data = await reader.ReadDataBlockAsync(first.ByteCount, CancellationToken.None);
        var second = await ReadCommandAsync(reader);
        var after = await reader.ReadLineAsync(CancellationToken.None);

        Assert.IsTrue(first.NoReply);
        AssertData(data, "hello");
        Assert.IsFalse(second.NoReply);
        Assert.AreEqual(MemcachedLineReadKind.ConnectionClosed, after.Kind);
    }

    [TestMethod]
    [DataRow("version\n", "version", DisplayName = "bare line feed")]
    [DataRow("version\r\r\n", "version\r", DisplayName = "only one carriage return is removed")]
    [DataRow("\r\n", "", DisplayName = "empty line")]
    public async Task ReadLineAsync_LineEnding_RemovesTheLineFeedAndOneCarriageReturn(string sent, string line)
    {
        var outcome = await Reader(sent).ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.Line, outcome.Kind);
        Assert.AreEqual(line, Encoding.UTF8.GetString(outcome.Line.Span));
    }

    [TestMethod]
    [DataRow(8, true, DisplayName = "exactly --max-line with its ending")]
    [DataRow(7, false, DisplayName = "one byte past --max-line")]
    public async Task ReadLineAsync_LineAgainstMaxLine_IsReadOrTooLong(int maxLine, bool read)
    {
        var outcome = await Reader("versio\r\n", maxLine).ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(read ? MemcachedLineReadKind.Line : MemcachedLineReadKind.LineTooLong, outcome.Kind);
    }

    [TestMethod]
    public async Task ReadLineAsync_LineWithNoEndPastMaxLine_IsTooLong()
    {
        var reader = new MemcachedCommandReader(
            new InMemoryConnection([Encoding.ASCII.GetBytes(new string('a', 8193))], peerHalfClosesWhenExhausted: false),
            ExchangeLimits.Default);

        var outcome = await reader.ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.LineTooLong, outcome.Kind);
        Assert.AreEqual(0, outcome.Line.Length);
    }

    [TestMethod]
    [DataRow("get ")]
    [DataRow("gets ")]
    [DataRow("gat 0 ")]
    [DataRow("gats 0 ")]
    public async Task ReadLineAsync_RetrievalLineWhereLongOnesAreAllowed_MayHoldOneMebibyte(string start)
    {
        var line = start + new string('k', 1048576 - start.Length - 2) + "\r\n";
        var reader = Reader(line, maxLine: 2);
        reader.AllowsLongRetrievalLines = true;

        var outcome = await reader.ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.Line, outcome.Kind);
        Assert.AreEqual(1048576 - 2, outcome.Line.Length);
    }

    [TestMethod]
    public async Task ReadLineAsync_RetrievalLinePastOneMebibyte_IsTooLong()
    {
        var reader = Reader("get " + new string('k', 1048576));
        reader.AllowsLongRetrievalLines = true;

        var outcome = await reader.ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.LineTooLong, outcome.Kind);
    }

    [TestMethod]
    public async Task ReadLineAsync_RetrievalLineBeforeLogin_IsHeldToMaxLine()
    {
        var reader = Reader("get " + new string('k', 20) + "\r\n", maxLine: 16);

        var outcome = await reader.ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.LineTooLong, outcome.Kind);
    }

    [TestMethod]
    public async Task ReadLineAsync_OtherLineWhereLongRetrievalsAreAllowed_IsHeldToMaxLine()
    {
        var reader = Reader("delete " + new string('k', 20) + "\r\n", maxLine: 16);
        reader.AllowsLongRetrievalLines = true;

        var outcome = await reader.ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.LineTooLong, outcome.Kind);
    }

    [TestMethod]
    public async Task ReadLineAsync_MaxLineOfZero_BoundsNoLine()
    {
        var reader = Reader(new string('a', 40000) + "\r\n", maxLine: 0);

        var outcome = await reader.ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(40000, outcome.Line.Length);
    }

    [TestMethod]
    public async Task ReadLineAsync_ClosedMidLine_IsConnectionClosed()
    {
        var outcome = await Reader("versio").ReadLineAsync(CancellationToken.None);

        Assert.AreEqual(MemcachedLineReadKind.ConnectionClosed, outcome.Kind);
    }

    [TestMethod]
    public async Task ReadDataBlockAsync_ClosedMidBlock_IsConnectionClosed()
    {
        var data = await Reader("hel").ReadDataBlockAsync(5, CancellationToken.None);

        Assert.AreEqual(MemcachedDataBlockReadKind.ConnectionClosed, data.Kind);
    }

    [TestMethod]
    public async Task ReadDataBlockAsync_BlockLargerThanTheFirstBuffer_ReadsItWhole()
    {
        var value = new string('v', 100_000);
        var reader = Reader(value + "\r\n");

        var data = await reader.ReadDataBlockAsync(value.Length, CancellationToken.None);

        AssertData(data, value);
    }

    [TestMethod]
    public async Task DiscardDataBlockAsync_OversizedBlock_DropsItAndItsTwoBytesUnchecked()
    {
        var reader = Reader(new string('v', 50_000) + "XXversion\r\n");

        var discarded = await reader.DiscardDataBlockAsync(50_000, CancellationToken.None);
        var next = await ReadCommandAsync(reader);

        Assert.IsTrue(discarded);
        Assert.AreEqual(MemcachedVerb.Version, next.Verb);
    }

    [TestMethod]
    public async Task DiscardDataBlockAsync_ClosedMidBlock_SaysSo()
    {
        var discarded = await Reader("vvv").DiscardDataBlockAsync(5, CancellationToken.None);

        Assert.IsFalse(discarded);
    }

    [TestMethod]
    public async Task ReadDataBlockAsync_NegativeByteCount_IsRefused()
    {
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            async () => await Reader("").ReadDataBlockAsync(-1, CancellationToken.None));
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(
            async () => await Reader("").DiscardDataBlockAsync(-1, CancellationToken.None));
    }

    private static MemcachedCommandReader Reader(string sent, long maxLine = 8192) =>
        new(
            new InMemoryConnection([Encoding.UTF8.GetBytes(sent)]),
            ExchangeLimits.Default with { MaxLineBytes = maxLine });

    private static async Task<MemcachedCommandLineOutcome> ReadOutcomeAsync(MemcachedCommandReader reader)
    {
        var line = await reader.ReadLineAsync(CancellationToken.None);
        Assert.AreEqual(MemcachedLineReadKind.Line, line.Kind);
        return MemcachedCommandLine.Read(line.Line.Span);
    }

    private static async Task<MemcachedCommand> ReadCommandAsync(MemcachedCommandReader reader)
    {
        var command = (await ReadOutcomeAsync(reader)).Command;
        Assert.IsNotNull(command);
        return command;
    }

    private static void AssertData(MemcachedDataBlockReadOutcome data, string value)
    {
        Assert.AreEqual(MemcachedDataBlockReadKind.Data, data.Kind);
        Assert.AreEqual(value, Encoding.UTF8.GetString(data.Value.Span));
    }
}
