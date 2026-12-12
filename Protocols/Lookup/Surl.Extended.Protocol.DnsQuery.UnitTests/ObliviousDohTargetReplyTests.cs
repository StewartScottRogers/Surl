using System.Text;

namespace Surl.Extended.Protocol.DnsQuery;

/// <summary>Reading a target's HTTP/1.1 answer as RFC 9112 section 6 frames it.</summary>
[TestClass]
public sealed class ObliviousDohTargetReplyTests
{
    [TestMethod]
    public void Read_AnAnswerWithAContentLength_IsCompleteAndKeepsOnlyThatManyBytes()
    {
        var reply = ObliviousDohTargetReply.Read(Bytes("HTTP/1.1 200 OK\r\ncontent-type: application/oblivious-dns-message\r\nContent-Length: 3\r\n\r\nabcde"), peerClosed: false);

        Assert.AreEqual(ObliviousDohTargetReplyState.Complete, reply.State);
        Assert.AreEqual(200, reply.Status!.Code);
        Assert.AreEqual("OK", reply.Status.ReasonPhrase);
        Assert.AreEqual("application/oblivious-dns-message", reply.ContentType);
        CollectionAssert.AreEqual("abc"u8.ToArray(), reply.Body);
    }

    [TestMethod]
    public void Read_AnAnswerWithNoContentLength_IsCompleteOnlyWhenTheTargetCloses()
    {
        var text = Bytes("HTTP/1.1 401 Unauthorized\r\n\r\nno key");

        var open = ObliviousDohTargetReply.Read(text, peerClosed: false);
        var closed = ObliviousDohTargetReply.Read(text, peerClosed: true);

        Assert.AreEqual(ObliviousDohTargetReplyState.NeedsMore, open.State);
        Assert.AreEqual(ObliviousDohTargetReplyState.Complete, closed.State);
        Assert.AreEqual(401, closed.Status!.Code);
        Assert.IsNull(closed.ContentType);
        CollectionAssert.AreEqual("no key"u8.ToArray(), closed.Body);
    }

    [TestMethod]
    public void Read_AStatusLineWithNoReasonPhrase_HasAnEmptyOne()
    {
        var reply = ObliviousDohTargetReply.Read(Bytes("HTTP/1.1 204\r\nContent-Length: 0\r\n\r\n"), peerClosed: false);

        Assert.AreEqual(string.Empty, reply.Status!.ReasonPhrase);
        Assert.IsEmpty(reply.Body!);
    }

    [TestMethod]
    public void Read_AHeadNotYetWhole_NeedsMoreUntilTheTargetClosesOrTheHeadIsTooLong()
    {
        Assert.AreEqual(ObliviousDohTargetReplyState.NeedsMore, ObliviousDohTargetReply.Read(Bytes("HTTP/1.1 200 OK\r\nContent-Le"), peerClosed: false).State);
        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(Bytes("HTTP/1.1 200 OK\r\nContent-Le"), peerClosed: true).State);
        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(new byte[ObliviousDohTargetReply.MaxHeadLength + 1], peerClosed: false).State);
    }

    [TestMethod]
    public void Read_AHeadPastTheLimitThatIsTerminated_IsUnreadable()
    {
        var head = "HTTP/1.1 200 OK\r\nX: " + new string('a', ObliviousDohTargetReply.MaxHeadLength) + "\r\n\r\n";

        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(Bytes(head), peerClosed: false).State);
    }

    [TestMethod]
    public void Read_ABodyShortOfItsContentLength_NeedsMoreThenIsUnreadableOnceTheTargetCloses()
    {
        var text = Bytes("HTTP/1.1 200 OK\r\nContent-Length: 9\r\n\r\nabc");

        Assert.AreEqual(ObliviousDohTargetReplyState.NeedsMore, ObliviousDohTargetReply.Read(text, peerClosed: false).State);
        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(text, peerClosed: true).State);
    }

    [TestMethod]
    public void Read_ABodyOfAnyLengthWithNoContentLengthPastTheLimit_IsUnreadable()
    {
        byte[] text = [.. Bytes("HTTP/1.1 200 OK\r\n\r\n"), .. new byte[DnsOverHttpsHandler.MaxObliviousMessageLength + 1]];

        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(text, peerClosed: false).State);
    }

    [TestMethod]
    public void Read_AContentLengthPastTheLimit_IsUnreadable()
    {
        var length = DnsOverHttpsHandler.MaxObliviousMessageLength + 1;

        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(Bytes($"HTTP/1.1 200 OK\r\nContent-Length: {length}\r\n\r\n"), peerClosed: false).State);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("garbage\r\n\r\n")]
    [DataRow("HTTP/2 200 OK\r\n\r\n")]
    [DataRow("HTTP/1.1\r\n\r\n")]
    [DataRow("HTTP/1.1 abc OK\r\n\r\n")]
    [DataRow("HTTP/1.1 100 Continue\r\n\r\n")]
    [DataRow("HTTP/1.1 199 Odd\r\n\r\n")]
    [DataRow("HTTP/1.1 600 Odd\r\n\r\n")]
    [DataRow("HTTP/1.1 200 OK\r\nno colon\r\n\r\n")]
    [DataRow("HTTP/1.1 200 OK\r\n: empty name\r\n\r\n")]
    [DataRow("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n0\r\n\r\n")]
    [DataRow("HTTP/1.1 200 OK\r\nContent-Length: 1\r\nContent-Length: 1\r\n\r\na")]
    [DataRow("HTTP/1.1 200 OK\r\nContent-Length: x\r\n\r\n")]
    [DataRow("HTTP/1.1 200 OK\r\nContent-Length: -1\r\n\r\n")]
    public void Read_AnAnswerThatIsNotReadable_IsUnreadable(string text) =>
        Assert.AreEqual(ObliviousDohTargetReplyState.Unreadable, ObliviousDohTargetReply.Read(Bytes(text + (text.EndsWith("\r\n\r\n", StringComparison.Ordinal) ? string.Empty : "\r\n\r\n")), peerClosed: true).State);

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);
}
