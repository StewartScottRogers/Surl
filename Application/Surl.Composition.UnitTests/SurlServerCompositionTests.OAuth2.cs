using System.Text;
using Surl.Protocol.Abstractions;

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
    public async Task ComposeAsync_AnOAuth2UserNamingNoAccount_FailsWithFailedInitBeforeAnythingBinds()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--user", "alice:pw", "--oauth2-public-client", "pub", "--oauth2-user", "ghost", "--oauth2-allow-http", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams,
            TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.FailedInit, start.Failure!.ExitCode);
        CollectionAssert.AreEqual(new[] { "(2) --oauth2-user: there is no account named ghost" }, start.Failure.Lines.ToArray());
    }

    [TestMethod]
    public async Task ComposeAsync_ASigningKeyFileThatIsNoKey_FailsWithCertificateProblemNamingTheFile()
    {
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--oauth2-public-client", "pub", "--oauth2-signing-key", "key.pem", "--oauth2-allow-http", "http://127.0.0.1:0/"),
            new StartTestSeams().Seams with { ReadStartFile = _ => "nothing"u8.ToArray() },
            TestContext.CancellationToken);

        Assert.IsNull(start.Serving);
        Assert.AreEqual(SurlExitCode.CertificateProblem, start.Failure!.ExitCode);
        StringAssert.StartsWith(start.Failure.Lines.Single(), "(58) OAuth 2.0 signing key file key.pem: ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithASigningKeyFile_PublishesThatKeyAtTheJwksPath()
    {
        using var ecdsa = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var pem = Encoding.UTF8.GetBytes(ecdsa.ExportPkcs8PrivateKeyPem());
        var expectedKeyId = Surl.Jose.JsonWebKey.FromEcdsa(ecdsa).Thumbprint();
        var connection = new FakeConnection(Encoding.ASCII.GetBytes("GET /oauth2/jwks HTTP/1.1\r\nHost: x\r\nConnection: close\r\n\r\n"));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse("--oauth2-public-client", "pub", "--oauth2-signing-key", "key.pem", "--oauth2-allow-http", "--allow-anonymous", "http://127.0.0.1:0/"),
            seams.Seams with { ReadStartFile = _ => pem },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        var reply = Encoding.ASCII.GetString(connection.WrittenBytes);
        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
        StringAssert.Contains(reply, $"\"kid\":\"{expectedKeyId}\"");
        Assert.DoesNotContain("\"d\":", reply);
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
