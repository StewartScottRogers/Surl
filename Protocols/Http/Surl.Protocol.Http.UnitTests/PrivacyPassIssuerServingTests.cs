using System.Text;
using Surl.Content;
using Surl.Http2;
using Surl.Http3;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;
using static Surl.Protocol.Http.HttpServerHarness;

namespace Surl.Protocol.Http;

/// <summary>The Privacy Pass issuer answering over each HTTP version through the real servers (ADR-0224 decision 3).</summary>
[TestClass]
public sealed class PrivacyPassIssuerServingTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static IContentFileSystem Files => StandardFileSystem();

    private static (TokenChallenge Challenge, PrivacyPassTokenRequester Requester, PendingIssuance Pending) Pending(PrivacyPassIssuerEndpoint endpoint)
    {
        Assert.IsTrue(TokenChallengeBuilder.TryBuild("issuer.example", "/hello.txt", "origin.example", out var challenge));
        var requester = new PrivacyPassTokenRequester(new SeededPrivacyPassRandom(11, "client"));

        return (challenge!, requester, requester.BeginIssuance(challenge!, endpoint.Issuer!.TokenKey));
    }

    private static byte[] Bytes(string head, byte[] body) => [.. Encoding.ASCII.GetBytes(head), .. body];

    [TestMethod]
    public async Task ServeAsync_Http11_ServesTheDirectoryThenIssuesATokenThatFinalizes()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var (challenge, requester, pending) = Pending(endpoint);
        var server = new HttpProtocolServer(new ContentStore(Root, Files, ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy()) { PrivacyPassIssuer = endpoint };
        var request = pending.Request.Encode();
        var connection = new InMemoryConnection(
        [
            Bytes("GET /.well-known/private-token-issuer-directory HTTP/1.1\r\nHost: x\r\n\r\n", []),
            Bytes($"POST /privacy-pass/token-request HTTP/1.1\r\nHost: x\r\nContent-Type: application/private-token-request\r\nAccept: application/private-token-response\r\nContent-Length: {request.Length}\r\nConnection: close\r\n\r\n", request),
        ]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token));

        var written = connection.WrittenBytes;
        var text = Latin1(written);
        StringAssert.StartsWith(text, "HTTP/1.1 200 OK\r\n");
        Assert.Contains("Content-Type: application/private-token-issuer-directory\r\n", text, StringComparison.Ordinal);
        Assert.Contains("Cache-Control: max-age=86400\r\n", text, StringComparison.Ordinal);
        Assert.Contains("Content-Type: application/private-token-response\r\n", text, StringComparison.Ordinal);
        var response = written[^256..];
        Assert.IsTrue(requester.TryFinishIssuance(pending, response, out var token));
        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([endpoint.Issuer!.TokenKey]).Check(token!.Encode(), challenge));
    }

    [TestMethod]
    public async Task ServeAsync_Http11WithoutTheOptIn_TheDirectoryPathIsAMissingFile()
    {
        var server = new HttpProtocolServer(new ContentStore(Root, Files, ContentExposureOptions.ServeEverythingInsideTheRoot), new AnonymousAuthenticationPolicy());
        var connection = new InMemoryConnection([Bytes("GET /.well-known/private-token-issuer-directory HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n", [])]);

        await server.ServeAsync(connection, Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token));

        StringAssert.StartsWith(Latin1(connection.WrittenBytes), "HTTP/1.1 404 ");
    }

    [TestMethod]
    [Timeout(30000, CooperativeCancellation = true)]
    public async Task ServeStreamAsync_Http2_ServesTheDirectoryAndIssuesAToken()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var (challenge, requester, pending) = Pending(endpoint);
        var store = new ContentStore(Root, Files, ContentExposureOptions.ServeEverythingInsideTheRoot);
        var context = Context(new RecordingExchangeLog(), new ManualTimeProvider(Now), Token);
        var answerer = new HttpRequestAnswerer(context, store, new AnonymousAuthenticationPolicy().StartHttpConnection(null), privacyPassIssuer: endpoint);
        var handler = new PrivacyPassDirectoryHandler(answerer, answerer, endpoint);

        var directory = new Http2TestStream(new Http2RequestHead("GET", "/.well-known/private-token-issuer-directory", "127.0.0.1:18050", [], null, true), isBodyAnnounced: false, Token);
        await new Http2StreamAnswerWriter(handler, context).ServeStreamAsync(directory.Stream, Token);
        var directoryResponse = Http2TestClient.Responses(directory.Connection.WrittenBytes)[1];

        var request = pending.Request.Encode();
        var issue = new Http2TestStream(new Http2RequestHead("POST", "/privacy-pass/token-request", "127.0.0.1:18050", [new("content-type", "application/private-token-request")], request.Length, false), isBodyAnnounced: true, Token);
        issue.Receive(request);
        issue.End();
        await new Http2StreamAnswerWriter(handler, context).ServeStreamAsync(issue.Stream, Token);
        var issueResponse = Http2TestClient.Responses(issue.Connection.WrittenBytes)[1];

        Assert.AreEqual("200", directoryResponse.Status);
        Assert.AreEqual("application/private-token-issuer-directory", directoryResponse.Fields.Single(field => field.Name == "content-type").Value);
        Assert.AreEqual("200", issueResponse.Status);
        Assert.AreEqual("application/private-token-response", issueResponse.Fields.Single(field => field.Name == "content-type").Value);
        Assert.IsTrue(requester.TryFinishIssuance(pending, issueResponse.Body.ToArray(), out var token));
        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([endpoint.Issuer!.TokenKey]).Check(token!.Encode(), challenge));
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_ServesTheDirectoryAndIssuesAToken()
    {
        var endpoint = PrivacyPassTestKeys.Endpoint();
        var (challenge, requester, pending) = Pending(endpoint);
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy(), PrivacyPassIssuer = endpoint };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/.well-known/private-token-issuer-directory"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);
        client.Send(4, [.. client.Request("POST", "/privacy-pass/token-request", ("content-type", "application/private-token-request")), .. Http3TestClient.Frame(Http3FrameType.Data, pending.Request.Encode())], fin: true);
        await client.UntilAsync(() => client.HasEnded(4), Token);

        var directory = client.Response(0);
        Assert.AreEqual("200", directory.Status);
        Assert.AreEqual("application/private-token-issuer-directory", directory.Fields.Single(field => field.Name == "content-type").Value);
        StringAssert.Contains(directory.BodyText, "\"token-type\":2");
        var issued = client.Response(4);
        Assert.AreEqual("200", issued.Status);
        Assert.AreEqual("application/private-token-response", issued.Fields.Single(field => field.Name == "content-type").Value);
        Assert.IsTrue(requester.TryFinishIssuance(pending, Encoding.Latin1.GetBytes(issued.BodyText), out var token));
        Assert.AreEqual(TokenCheckResult.Accepted, new PrivacyPassTokenChecker([endpoint.Issuer!.TokenKey]).Check(token!.Encode(), challenge));
    }

    [TestMethod]
    [Timeout(60000, CooperativeCancellation = true)]
    public async Task Http3ProtocolServer_WithoutTheOptIn_TheDirectoryPathIsAMissingFile()
    {
        using var client = new Http3TestClient { ProtocolServerPolicy = new AnonymousAuthenticationPolicy() };
        await client.StartAsync(Token);

        client.Send(0, client.Request("GET", "/.well-known/private-token-issuer-directory"), fin: true);
        await client.UntilAsync(() => client.HasEnded(0), Token);

        Assert.AreEqual("404", client.Response(0).Status);
    }
}
