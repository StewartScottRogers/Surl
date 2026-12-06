using System.Text;
using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>
/// A session's closing writes when its CONNECT stream can take no more bytes (ADR-0006 amendment 4,
/// decisions 3 to 6): the test has a DATAGRAM capsule echoed on the stream and withholds the stream's
/// credit, acknowledging everything so the connection stays alive.
/// </summary>
public sealed partial class WebTransportSessionTests
{
    private const ulong H3NoError = 0x100;
    private const ulong H3FrameUnexpected = 0x105;
    private const ulong H3ExcessiveLoad = 0x107;
    private const string ExcessiveLoadNote = "Stream 0 was reset with ExcessiveLoad: WT_CLOSE_SESSION could not be written within the 1 s deadline.";
    private const string DeadlinePassedNote = "Session 0's closing writes did not finish within the 1 s deadline; the connection closes without them.";
    private const string CancelledNote = "Session 0 is closing: the exchange was cancelled.";
    private const string ShutdownNote = "Session 0 is closing for shutdown.";
    private const string AnsweringCloseNote = "Session 0 is answering the client's close with FIN.";
    private const string DataLimitNote = "Session 0 was closed: its payload reached --max-filesize (110004 bytes).";

    private static readonly string DataLimitCloseHex = "6843" + "1E" + "00000001" + Convert.ToHexString(Encoding.ASCII.GetBytes("session data limit reached"));
    private static readonly string ShutdownCloseHex = "6843" + "18" + "00000000" + Convert.ToHexString(Encoding.ASCII.GetBytes("server shutting down"));

    private static ExchangeLimits FourByteUploadLimit => ExchangeLimits.Default with { MaxUploadBytes = 4 };

    // The stall's DATAGRAM capsule counts toward the limit, so a stalled session passes it only with PassTheDataLimitAsync's four bytes.
    private static ExchangeLimits FourBytesPastTheStallLimit => ExchangeLimits.Default with { MaxUploadBytes = UnitTestWebTransport.StallPayloadLength + 4 };

    [TestMethod]
    public async Task ServeStreamAsync_DataLimitWithAStalledConnectStream_ResetsItWithExcessiveLoadAfterOneSecondAndKeepsTheConnection()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, time) = await UnitTestWebTransport.StartAsync(client, Token, limits: FourBytesPastTheStallLimit);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        await UnitTestWebTransport.StallConnectStreamAsync(client, Token);

        await PassTheDataLimitAsync(client, log);
        Assert.AreEqual(WebTransportHttp3Codes.SessionGone, client.ResetCode(4), "The session's streams end at once.");
        time.Advance(TimeSpan.FromMilliseconds(999));
        await AssertStillServingAsync(client, 8);
        Assert.IsNull(client.ResetCode(0), "Not before one second.");

        time.Advance(TimeSpan.FromMilliseconds(1));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.ResetCode(0) is not null && client.StopSendingCode(0) is not null, Token);

        Assert.AreEqual(H3ExcessiveLoad, client.ResetCode(0));
        Assert.AreEqual(H3ExcessiveLoad, client.StopSendingCode(0));
        await UnitTestWebTransport.WaitForNoteAsync(log, ExcessiveLoadNote, Token);
        await UnitTestWebTransport.WaitForNoteAsync(log, "WebTransport session 0 has ended.", Token);
        await AssertStillServingAsync(client, 12);
        Assert.IsNull(client.CloseCode, "The connection stays open.");
    }

    [TestMethod]
    public async Task ServeStreamAsync_DataLimitWhileAnEchoIsBlockedAndCreditComesInTime_SendsWholeCapsulesThenCloseSessionThenFin()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, limits: FourBytesPastTheStallLimit);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        var echo = await UnitTestWebTransport.StallConnectStreamAsync(client, Token);
        await PassTheDataLimitAsync(client, log);

        GrantConnectStreamCredit(client);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.StreamSent(0).Fin, Token);

        Assert.AreEqual(echo + DataLimitCloseHex, Convert.ToHexString([.. client.Response(0).Body]));
        Assert.IsNull(client.ResetCode(0));
        Assert.DoesNotContain(ExcessiveLoadNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeStreamAsync_DataLimitOnAStoppedConnectStream_NotesThatItWasResetAlready()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, limits: FourByteUploadLimit);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        UnitTestWebTransport.StopSending(client, 0, ClientCode);

        client.Send(4, Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex + "61626364"));

        await UnitTestWebTransport.WaitForNoteAsync(log, "Session 0's CONNECT stream was reset already.", Token);
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionErrorWhileTheDataLimitCloseIsStalled_ClosesTheConnectionWithoutTheClockMoving()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, limits: FourBytesPastTheStallLimit);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        await UnitTestWebTransport.StallConnectStreamAsync(client, Token);
        await PassTheDataLimitAsync(client, log);

        SendSecondSettings(client);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.CloseCode is not null, Token);

        Assert.AreEqual(H3FrameUnexpected, client.CloseCode);
        Assert.IsNull(client.ResetCode(0), "No deadline passed.");
        Assert.DoesNotContain(ExcessiveLoadNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_ShutdownGraceEndsWhileTheDataLimitCloseIsStalled_KeepsItsOneSecondThenClosesTheConnection()
    {
        using var cancellation = new CancellationTokenSource();
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, limits: FourBytesPastTheStallLimit, exchangeToken: cancellation.Token, clock: clock);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        await UnitTestWebTransport.StallConnectStreamAsync(client, Token);
        await CancelAndAwaitTheGraceTimerAsync(client, clock, cancellation);
        clock.Advance(TimeSpan.FromMilliseconds(4500));
        await PassTheDataLimitAsync(client, log);

        clock.Advance(TimeSpan.FromMilliseconds(500));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => FrameIndex(client, 3, "070108") >= 0, Token);
        await SettleAsync(client);
        Assert.IsNull(client.CloseCode, "The data limit's close still has half its second.");
        Assert.IsNull(client.ResetCode(0));

        clock.Advance(TimeSpan.FromMilliseconds(500));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.CloseCode is not null, Token);

        Assert.AreEqual(H3NoError, client.CloseCode);
        Assert.Contains(ExcessiveLoadNote, log.Notes);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "--max-time: the exchange token alone")]
    [DataRow(true, DisplayName = "Shutdown: ShutdownToken too")]
    public async Task ServeAsync_CancelledWithAStalledConnectStream_ClosesTheConnectionOneSecondAfterTheGrace(bool isShutdown)
    {
        using var cancellation = new CancellationTokenSource();
        using var shutdown = new CancellationTokenSource();
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, exchangeToken: cancellation.Token, shutdownToken: shutdown.Token, clock: clock);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        await UnitTestWebTransport.StallConnectStreamAsync(client, Token);
        var closingNote = isShutdown ? ShutdownNote : CancelledNote;
        if (isShutdown)
        {
            await shutdown.CancelAsync();
        }

        await CancelAndAwaitTheGraceTimerAsync(client, clock, cancellation);
        clock.Advance(WebTransportApplicationProtocol.ShutdownGrace);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => log.Notes.Contains(closingNote) && FrameIndex(client, 3, "070104") >= 0, Token);
        clock.Advance(TimeSpan.FromMilliseconds(999));
        await SettleAsync(client);
        Assert.IsNull(client.CloseCode, "Not before six seconds.");
        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.CloseCode is not null, Token);

        Assert.AreEqual(H3NoError, client.CloseCode);
        Assert.IsFalse(client.StreamSent(0).Fin);
        Assert.DoesNotContain(ShutdownCloseHex, UnitTestWebTransport.SentHex(client, 0));
        Assert.Contains(DeadlinePassedNote, log.Notes);
        Assert.DoesNotContain(isShutdown ? CancelledNote : ShutdownNote, log.Notes);
    }

    [TestMethod]
    public async Task ServeAsync_CreditComesWithinTheClosingSecond_SendsTheEchoThenTheDrainThenCloseSessionAndFin()
    {
        using var cancellation = new CancellationTokenSource();
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var clock = new UnitTestTimerRecordingClock();
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, exchangeToken: cancellation.Token, clock: clock);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        var opened = await OpenTheCongestionWindowAsync(client);
        var echo = await UnitTestWebTransport.StallConnectStreamAsync(client, Token);
        await CancelAndAwaitTheGraceTimerAsync(client, clock, cancellation);
        clock.Advance(WebTransportApplicationProtocol.ShutdownGrace);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => log.Notes.Contains(CancelledNote), Token);

        GrantConnectStreamCredit(client);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.StreamSent(0).Fin && client.CloseCode is not null, Token);

        Assert.AreEqual(opened + echo + UnitTestWebTransport.DrainSessionCapsuleHex + ShutdownCloseHex, Convert.ToHexString([.. client.Response(0).Body]));
        Assert.DoesNotContain(DeadlinePassedNote, log.Notes);
    }

    // CONNECTION_CLOSE drops what the congestion window still holds back, so a test that reads the last bytes of a
    // session whose connection then closes first has two large capsules echoed and acknowledged: the window then
    // takes all a stall leaves unsent. The credit granted leaves 32 KiB, as a stall expects. Returns the capsules, as hex.
    private async Task<string> OpenTheCongestionWindowAsync(Http3TestQuicClient client)
    {
        const int PayloadLength = 100000;
        const int EchoFrameLength = 5 + 5 + PayloadLength;
        var sent = client.StreamSent(0).Data.Length;
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicMaxStreamDataFrame(0, (ulong)(sent + (2 * EchoFrameLength) + 32768))));
        var capsules = string.Empty;
        for (var echoes = 1; echoes <= 2; echoes++)
        {
            capsules += UnitTestWebTransport.SendDatagramCapsule(client, PayloadLength);
            var expected = sent + (echoes * EchoFrameLength);
            await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.StreamSent(0).Data.Length == expected, Token);
        }

        return capsules;
    }

    [TestMethod]
    [DataRow(false, DisplayName = "An idle CONNECT stream")]
    [DataRow(true, DisplayName = "A stalled CONNECT stream")]
    public async Task ServeAsync_ConnectionErrorOutsideShutdown_ClosesTheConnectionAtOnceWithNoCapsule(bool isStalled)
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        if (isStalled)
        {
            await UnitTestWebTransport.StallConnectStreamAsync(client, Token);
        }

        SendSecondSettings(client);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.CloseCode is not null, Token);

        Assert.AreEqual(H3FrameUnexpected, client.CloseCode);
        Assert.DoesNotContain(ShutdownCloseHex, UnitTestWebTransport.SentHex(client, 0));
        Assert.IsFalse(client.StreamSent(0).Fin);
        Assert.IsFalse(log.Notes.Any(note => note.StartsWith("Session 0 is closing", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ServeAsync_ClientFinishesTheConnectStreamBehindABlockedWrite_ResetsTheServerHalfWithSessionGoneAfterOneSecond()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, time) = await StartWithABlockedFlowControlCapsuleAsync(client);

        client.Send(0, [], fin: true);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => log.Notes.Contains(AnsweringCloseNote), Token);
        time.Advance(TimeSpan.FromMilliseconds(999));
        await SettleAsync(client);
        Assert.IsNull(client.ResetCode(0), "Not before one second.");

        time.Advance(TimeSpan.FromMilliseconds(1));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.ResetCode(0) is not null, Token);

        Assert.AreEqual(WebTransportHttp3Codes.SessionGone, client.ResetCode(0));
        Assert.IsFalse(client.StreamSent(0).Fin);
        await UnitTestWebTransport.WaitForNoteAsync(log, "Session 0's FIN could not be written within the 1 s deadline; the server's half of the CONNECT stream was reset WT_SESSION_GONE.", Token);
        await AssertStillServingAsync(client, 8);
        Assert.IsNull(client.CloseCode, "The connection stays open.");
    }

    [TestMethod]
    public async Task ServeAsync_ClientClosesBehindABlockedWriteAndCreditComesInTime_SendsItWholeThenFin()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await StartWithABlockedFlowControlCapsuleAsync(client);
        client.Send(0, UnitTestWebTransport.Data("6843" + "04" + "00000000"), fin: true);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => log.Notes.Contains(AnsweringCloseNote), Token);

        GrantConnectStreamCredit(client);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.StreamSent(0).Fin, Token);

        Assert.EndsWith(UnitTestWebTransport.LimitCapsuleHex("990B4D3D", 13), Convert.ToHexString([.. client.Response(0).Body]));
        Assert.IsNull(client.ResetCode(0));
    }

    [TestMethod]
    public async Task ServeAsync_ConnectionErrorDuringTheShutdownDrain_ClosesTheSessionThenTheConnectionWithTheErrorsCode()
    {
        using var cancellation = new CancellationTokenSource();
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(client, Token, exchangeToken: cancellation.Token);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        await cancellation.CancelAsync();
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => FrameIndex(client, 0, UnitTestWebTransport.DrainSessionCapsuleHex) >= 0, Token);

        SendSecondSettings(client);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.CloseCode is not null, Token);

        Assert.AreEqual(H3FrameUnexpected, client.CloseCode);
        Assert.AreEqual(UnitTestWebTransport.DrainSessionCapsuleHex + ShutdownCloseHex, Convert.ToHexString([.. client.Response(0).Body]));
        Assert.IsTrue(client.StreamSent(0).Fin);
        Assert.Contains(CancelledNote, log.Notes);
    }

    // A DATAGRAM capsule whose echo leaves one byte of the CONNECT stream's unsent room, then a stream payload
    // that makes the session raise WT_MAX_DATA: that capsule's write begins and waits, and the reader is free.
    private async Task<(RecordingExchangeLog Log, ManualTimeProvider Time)> StartWithABlockedFlowControlCapsuleAsync(Http3TestQuicClient client)
    {
        var sink = new UnitTestRecordingDecryptedBytesSink();
        var started = await UnitTestWebTransport.StartAsync(
            client,
            Token,
            clientSettings: UnitTestWebTransport.FlowControlSettings(),
            flowControlSettings: new WebTransportFlowControlSettings(2, 8),
            decryptedBytes: sink);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);

        // 32768 bytes of credit and 65536 unsent, less one: the response so far, then the DATA frame's and capsule's 10 bytes of framing.
        UnitTestWebTransport.SendDatagramCapsule(client, 32768 + 65536 - 1 - client.StreamSent(0).Data.Length - 10);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.OneRttFrames<QuicStreamDataBlockedFrame>().Any(frame => frame.StreamId == 0), Token);
        client.Send(4, Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex + "6162636465"));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => sink.HasBegunSending("990B4D3D"), Token);
        return started;
    }

    // A second SETTINGS on the control stream is a connection error, H3_FRAME_UNEXPECTED (RFC 9114 section 7.2.4).
    private static void SendSecondSettings(Http3TestQuicClient client) =>
        client.Send(Http3TestQuicClient.ControlStreamId, UnitTestWebTransport.WebTransportSettings);

    private static void GrantConnectStreamCredit(Http3TestQuicClient client) =>
        client.Flow.DeliverFromClient(client.Quic.SealOneRtt(new QuicMaxStreamDataFrame(0, 1048576)));

    // Lets the server's tasks act on what has happened, for an assertion that something has not.
    private async Task SettleAsync(Http3TestQuicClient client)
    {
        await Task.Delay(50, Token);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => true, Token);
    }

    // Four bytes on a stream of the session; returns once the session has ended that stream and noted the close, whose second has then begun.
    private async Task PassTheDataLimitAsync(Http3TestQuicClient client, RecordingExchangeLog log)
    {
        client.Send(4, Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex + "61626364"));
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => log.Notes.Contains(DataLimitNote) && client.ResetCode(4) is not null && client.StopSendingCode(4) is not null, Token);
    }

    // An ordinary request is answered, so the connection is open and the server has had time to act.
    private async Task AssertStillServingAsync(Http3TestQuicClient client, ulong streamId)
    {
        client.Send(streamId, client.Request("GET", "/"), fin: true);
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.StreamSent(streamId).Fin, Token);
    }

    // Surl.Http3 starts timing the shutdown grace on its own task once the exchange is cancelled.
    private async Task CancelAndAwaitTheGraceTimerAsync(Http3TestQuicClient client, UnitTestTimerRecordingClock clock, CancellationTokenSource cancellation)
    {
        await cancellation.CancelAsync();
        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => clock.HasTimerSetFor(WebTransportApplicationProtocol.ShutdownGrace), Token);
    }
}
