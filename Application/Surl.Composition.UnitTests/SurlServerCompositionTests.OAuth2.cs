namespace Surl.Composition;

/// <summary>
/// <c>--oauth2-client</c> reaching the composed HTTP server and HTTP/3 server through their one shared provider
/// (ADR-0211, BL-2627), over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    [TestMethod]
    public async Task ComposeAsync_HttpWithAnOAuth2Client_AnswersTheClientsGetOnTheTokenPathAsARefusedRequest()
    {
        var reply = await ReplyToOneHttpGetAsync("--oauth2-client", "app:s3cret", "--oauth2-allow-http", "--oauth2-token-path", "/absent");

        StringAssert.StartsWith(reply, "HTTP/1.1 400 ");
        StringAssert.Contains(reply, "invalid_request");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithNoOAuth2Client_HasNoProviderPath()
    {
        var reply = await ReplyToOneHttpGetAsync();

        StringAssert.StartsWith(reply, "HTTP/1.1 404 ");
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithAnOAuth2Client_AnswersTheTokenPathFromTheSharedProvider()
    {
        var fields = await ReplyFieldsToOneHttp3GetAsync("--oauth2-client", "app:s3cret", "--oauth2-token-path", "/absent");

        CollectionAssert.Contains(fields, ":status: 400");
    }
}