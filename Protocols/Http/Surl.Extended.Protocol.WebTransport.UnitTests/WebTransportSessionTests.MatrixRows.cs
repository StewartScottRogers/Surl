using Surl.Protocol.Abstractions;
using Surl.Quic;

namespace Surl.Extended.Protocol.WebTransport;

/// <summary>Tests that prove single rows of WebTransport.md: the Reliable Size, the echo cap, the silence after WT_CLOSE_SESSION and the 200 before any capsule.</summary>
public sealed partial class WebTransportSessionTests
{
    // The header of a server unidirectional stream: 0x54 as a two-byte variable-length integer, then session ID 0.
    private const int ServerUnidirectionalHeaderLength = 3;

    [TestMethod]
    public async Task ServeAsync_ClientClosesTheSession_ResetsEachStreamAtOrAboveTheHeaderLength()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingResetStreamAt);
        await UnitTestWebTransport.StartAsync(client, Token, openQpackStreams: false, resetStreamAt: true);
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        client.Send(4, Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex + "61"));
        client.Send(Http3TestQuicClient.EncoderStreamId, Convert.FromHexString(UnitTestWebTransport.UnidirectionalHeaderHex + "62"));
        await client.UntilAsync(() => client.StreamSent(4).Data.Length == 1 && client.StreamSent(UnitTestWebTransport.ServerAnswerStreamId).Data.Length == 4, Token);

        client.Send(0, UnitTestWebTransport.Data("6843" + "06" + "00000007" + "6279"), fin: true);
        await client.UntilAsync(() => client.StreamSent(0).Fin, Token);

        var resets = client.OneRttFrames<QuicResetStreamAtFrame>().ToList();
        var answer = resets.Single(frame => frame.StreamId == UnitTestWebTransport.ServerAnswerStreamId);
        Assert.AreEqual(WebTransportHttp3Codes.SessionGone, answer.ApplicationErrorCode);
        Assert.IsGreaterThanOrEqualTo((ulong)ServerUnidirectionalHeaderLength, answer.ReliableSize, "WTH3 4.4: the Reliable Size keeps the stream header the server wrote.");
        Assert.IsLessThanOrEqualTo(answer.FinalSize, answer.ReliableSize);
        Assert.AreEqual(WebTransportHttp3Codes.SessionGone, resets.Single(frame => frame.StreamId == 4).ApplicationErrorCode);
        Assert.IsEmpty(client.OneRttFrames<QuicResetStreamFrame>().Where(frame => frame.StreamId is 4 or UnitTestWebTransport.ServerAnswerStreamId).ToList(), "reset_stream_at was agreed, so RESET_STREAM_AT is the only reset.");
    }

    [TestMethod]
    public async Task ServeStreamAsync_ClientSends65537BytesWhileTheEchoWriteIsBlocked_ReadsNoMoreThan65536()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        var (log, _) = await UnitTestWebTransport.StartAsync(
            client,
            Token,
            clientSettings: UnitTestWebTransport.FlowControlSettings(maxData: 2),
            limits: ExchangeLimits.Default with { MaxUploadBytes = WebTransportSession.EchoChunkLength + 1 });
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        var limitNote = $"Session 0 was closed: its payload reached --max-filesize ({WebTransportSession.EchoChunkLength + 1} bytes).";

        var payload = Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex).Concat(Enumerable.Repeat((byte)0x61, WebTransportSession.EchoChunkLength + 1)).ToArray();
        foreach (var piece in payload.Chunk(1000))
        {
            client.Send(4, piece);
        }

        await UnitTestWebTransport.AcknowledgeUntilAsync(client, () => client.StreamSent(4).Data.Length == 2, Token);
        await SettleAsync(client);
        Assert.DoesNotContain(limitNote, log.Notes, "The echo write waits for the client's WT_MAX_DATA, and the stream is not read meanwhile: at most 65536 bytes were read.");

        client.Send(0, UnitTestWebTransport.Data(UnitTestWebTransport.LimitCapsuleHex("990B4D3D", 1048576)));
        await UnitTestWebTransport.WaitForNoteAsync(log, limitNote, Token);
    }

    [TestMethod]
    public async Task ServeAsync_DatagramsReachMaxFilesize_OpenNoStreamAndSendNoDatagramAfterTheCloseSession()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token, limits: ExchangeLimits.Default with { MaxUploadBytes = 2 });
        await UnitTestWebTransport.OpenSessionAsync(client, Token);
        UnitTestWebTransport.SendDatagram(client, "00" + "6869");
        await client.UntilAsync(() => client.StreamSent(0).Fin, Token);
        var closed = Convert.ToHexString(client.StreamSent(0).Data);

        UnitTestWebTransport.SendDatagram(client, "00" + "6F6B");
        client.Send(4, Convert.FromHexString(UnitTestWebTransport.BidirectionalHeaderHex + "61"));
        client.Send(Http3TestQuicClient.EncoderStreamId, Convert.FromHexString(UnitTestWebTransport.UnidirectionalHeaderHex + "62"));
        await SettleAsync(client);

        Assert.IsFalse(client.OneRttFrames<QuicDatagramFrame>().Any(), "WTH3 6: no datagram after the WT_CLOSE_SESSION.");
        Assert.IsEmpty(client.StreamSent(UnitTestWebTransport.ServerAnswerStreamId).Data, "No server stream is opened for the session.");
        Assert.AreEqual(closed, Convert.ToHexString(client.StreamSent(0).Data), "Nothing more is written on the CONNECT stream.");
        Assert.IsEmpty(client.StreamSent(4).Data);
    }

    [TestMethod]
    public async Task ServeAsync_CapsuleSentWithTheConnect_IsAnsweredAfterTheStatus200()
    {
        using var client = new Http3TestQuicClient(UnitTestWebTransport.ClientOfferingDatagramFrames);
        await UnitTestWebTransport.StartAsync(client, Token);

        client.Send(0, [.. UnitTestWebTransport.Connect(client), .. UnitTestWebTransport.Data("00" + "02" + "6869")]);
        await client.UntilAsync(() => client.Response(0).Body.Count == 4, Token);

        var response = client.Response(0);
        Assert.AreEqual("200", response.Status);
        Assert.AreEqual("00026869", Convert.ToHexString([.. response.Body]), "The capsule is echoed only after the 200 went out.");
        Assert.AreEqual(0x01, client.StreamSent(0).Data[0], "The first frame on the CONNECT stream is the HEADERS frame holding the 200 (RFC 9114 section 7.2.2).");
    }
}
