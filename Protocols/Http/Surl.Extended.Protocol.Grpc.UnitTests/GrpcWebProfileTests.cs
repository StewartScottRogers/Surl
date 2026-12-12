namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// How a gRPC-Web request's <c>content-type</c> and <c>accept</c> decide the answer (PROTOCOL-WEB
/// "Content-Type" and "Text-encoded (response) streams"; ADR-0116 amendment 2, decisions 10 and 12).
/// </summary>
[TestClass]
public sealed class GrpcWebProfileTests
{
    [TestMethod]
    [DataRow("application/grpc", null)]
    [DataRow("application/grpc+proto", null)]
    [DataRow("application/grpc-webx", null)]
    [DataRow("application/grpc-web-textx", null)]
    [DataRow("application/grpc-web-text-proto", null)]
    [DataRow("text/plain", null)]
    public void Read_NotGrpcWeb_IsNull(string mediaType, string? accept) =>
        Assert.IsNull(GrpcWebProfile.Read(mediaType, accept));

    [TestMethod]
    [DataRow("application/grpc-web", true, "application/grpc-web")]
    [DataRow("application/grpc-web+proto", true, "application/grpc-web+proto")]
    [DataRow("APPLICATION/GRPC-WEB+PROTO", true, "application/grpc-web+proto")]
    [DataRow("application/grpc-web+json", false, "application/grpc-web")]
    [DataRow("application/grpc-web+thrift", false, "application/grpc-web")]
    [DataRow("application/grpc-web-text", true, "application/grpc-web-text")]
    [DataRow("application/grpc-web-text+proto", true, "application/grpc-web-text+proto")]
    [DataRow("application/grpc-web-text+json", false, "application/grpc-web-text")]
    public void Read_GrpcWeb_SaysWhetherTheFormatIsServedAndTheReplyContentType(string mediaType, bool isServed, string replyContentType)
    {
        var profile = GrpcWebProfile.Read(mediaType, null);

        Assert.IsNotNull(profile);
        Assert.AreEqual(isServed, profile.IsServed);
        Assert.AreEqual(replyContentType, profile.ReplyContentType);
        Assert.AreEqual(mediaType.Contains("-text", StringComparison.OrdinalIgnoreCase), profile.IsRequestText);
        Assert.AreEqual(profile.IsRequestText, profile.IsReplyText);
    }

    [TestMethod]
    [DataRow("application/grpc-web", "application/grpc-web-text", true)]
    [DataRow("application/grpc-web", "Application/Grpc-Web-Text+proto; q=0.9", true)]
    [DataRow("application/grpc-web-text", "application/grpc-web", false)]
    [DataRow("application/grpc-web-text", "text/html, application/grpc-web+proto", false)]
    [DataRow("application/grpc-web-text", "application/grpc-web, application/grpc-web-text", true)]
    [DataRow("application/grpc-web-text", "*/*", true)]
    [DataRow("application/grpc-web", "*/*", false)]
    public void Read_Accept_DecidesWhetherTheReplyIsText(string mediaType, string accept, bool isReplyText) =>
        Assert.AreEqual(isReplyText, GrpcWebProfile.Read(mediaType, accept)!.IsReplyText);
}
