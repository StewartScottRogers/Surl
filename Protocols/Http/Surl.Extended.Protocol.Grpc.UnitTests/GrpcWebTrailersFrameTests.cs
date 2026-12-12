using System.Text;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The trailers frame of PROTOCOL-WEB "Message framing": flag <c>10000000b</c>, a 4-byte big-endian
/// length, HTTP/1 header lines each ended by CRLF (ADR-0116 amendment 2, decision 11).
/// </summary>
[TestClass]
public sealed class GrpcWebTrailersFrameTests
{
    [TestMethod]
    public void Write_Ok_IsTheFlagTheLength16AndGrpcStatus0()
    {
        var frame = GrpcWebTrailersFrame.Write(GrpcStatus.Ok, []);

        CollectionAssert.AreEqual(
            (byte[])[0x80, 0x00, 0x00, 0x00, 0x10, 0x67, 0x72, 0x70, 0x63, 0x2D, 0x73, 0x74, 0x61, 0x74, 0x75, 0x73, 0x3A, 0x20, 0x30, 0x0D, 0x0A],
            frame);
    }

    [TestMethod]
    public void Write_AStatusWithATextAndMetadata_PutsGrpcMessageThenTheMetadataLowerCasedInOrder()
    {
        var status = new GrpcStatus(GrpcStatusCode.Unauthenticated, "no thanks");
        KeyValuePair<string, string>[] metadata = [new("WWW-Authenticate", "Basic realm=\"x\""), new("X-Second", "2")];

        var frame = GrpcWebTrailersFrame.Write(status, metadata);

        const string text = "grpc-status: 16\r\ngrpc-message: no thanks\r\nwww-authenticate: Basic realm=\"x\"\r\nx-second: 2\r\n";
        Assert.AreEqual(0x80, frame[0]);
        Assert.AreEqual(text.Length, (frame[1] << 24) | (frame[2] << 16) | (frame[3] << 8) | frame[4]);
        Assert.AreEqual(text, Encoding.UTF8.GetString(frame, 5, frame.Length - 5));
    }
}
