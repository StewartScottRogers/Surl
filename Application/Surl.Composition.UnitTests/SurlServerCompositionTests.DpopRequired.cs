using System.Text;
using System.Threading.Channels;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// <c>--dpop-required</c> reaching the composed HTTP server and HTTP/3 server through their one shared requirement (ADR-0223,
/// BL-2741), over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string BearerRequest = "GET / HTTP/1.1\r\nHost: x\r\nAuthorization: Bearer t0ken\r\nConnection: close\r\n\r\n";

    [TestMethod]
    public async Task ComposeAsync_HttpWithDpopRequired_RefusesABearerTokenAndOffersTheDpopScheme()
    {
        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(BearerRequest, "--dpop-required");

        StringAssert.StartsWith(reply, "HTTP/1.1 401 ");
        StringAssert.Contains(reply, "WWW-Authenticate: DPoP error=\"invalid_token\", algs=\"ES256 PS256 RS256\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutDpopRequired_TakesABearerTokenAsBefore()
    {
        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(BearerRequest);

        Assert.DoesNotContain("HTTP/1.1 401 ", reply);
        Assert.DoesNotContain("DPoP", reply);
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithDpopRequired_OffersTheDpopSchemeToAClientWithNoCredentials()
    {
        var fields = await ReplyFieldsToOneAuthenticatedHttp3RequestAsync("--dpop-required");

        CollectionAssert.Contains(fields, ":status: 401");
        Assert.IsTrue(fields.Any(field => field.StartsWith("www-authenticate: DPoP algs=", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ComposeAsync_Http3WithoutDpopRequired_OffersNoDpopScheme()
    {
        var fields = await ReplyFieldsToOneAuthenticatedHttp3RequestAsync();

        Assert.IsFalse(fields.Any(field => field.Contains("DPoP", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithDpopRequiredAndAnOAuth2Client_IssuesADpopBoundTokenForAProofAndABearerOneForNone()
    {
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

        var bound = await ReplyToOneAuthenticatedHttpRequestAsync(TokenRequest(Proof(key)), "--dpop-required", "--oauth2-client", "app:s3cret", "--oauth2-allow-http");
        var unbound = await ReplyToOneAuthenticatedHttpRequestAsync(TokenRequest(null), "--dpop-required", "--oauth2-client", "app:s3cret", "--oauth2-allow-http");

        StringAssert.Contains(bound, "\"token_type\":\"DPoP\"");
        StringAssert.Contains(unbound, "\"token_type\":\"Bearer\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithoutDpopRequiredAndAnOAuth2Client_IgnoresTheDpopHeaderOfATokenRequest()
    {
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(TokenRequest(Proof(key)), "--oauth2-client", "app:s3cret", "--oauth2-allow-http");

        StringAssert.Contains(reply, "\"token_type\":\"Bearer\"");
    }

    private static string TokenRequest(string? proof)
    {
        const string body = "grant_type=client_credentials";

        return "POST /oauth2/token HTTP/1.1\r\nHost: 127.0.0.1\r\nAuthorization: Basic YXBwOnMzY3JldA==\r\nContent-Type: application/x-www-form-urlencoded\r\n"
            + "Content-Length: " + body.Length + "\r\n" + (proof is null ? string.Empty : "DPoP: " + proof + "\r\n") + "Connection: close\r\n\r\n" + body;
    }

    private static string Proof(System.Security.Cryptography.ECDsa key)
    {
        var claims = $"{{\"jti\":\"j1\",\"htm\":\"POST\",\"htu\":\"http://127.0.0.1/oauth2/token\",\"iat\":{new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds()}}}";
        var header = "{\"typ\":\"dpop+jwt\",\"alg\":\"ES256\",\"jwk\":" + Surl.Jose.JsonWebKey.FromEcdsa(key).ToJson() + "}";
        var input = Surl.Jose.Base64Url.Encode(Encoding.UTF8.GetBytes(header)) + "." + Surl.Jose.Base64Url.Encode(Encoding.UTF8.GetBytes(claims));
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return input + "." + Surl.Jose.Base64Url.Encode(signature);
    }

    private async Task<string> ReplyToOneAuthenticatedHttpRequestAsync(string request, params string[] options)
    {
        var connection = new FakeConnection(Encoding.ASCII.GetBytes(request));
        var seams = new StartTestSeams(new FakeListenerFactory
        {
            ConnectionsByScheme = new Dictionary<string, Task<FakeConnection>> { ["http"] = Task.FromResult(connection) },
        });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--user", ":t0ken", "http://127.0.0.1:0/"]),
            seams.Seams with { TimeProvider = new SteppingTimeProvider() },
            TestContext.CancellationToken);
        await using var serving = start.Serving!;

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);
        await connection.Disposed.Task.WaitAsync(TestContext.CancellationToken);
        await stop.CancelAsync();
        await serve;

        return Encoding.ASCII.GetString(connection.WrittenBytes);
    }

    private async Task<List<string>> ReplyFieldsToOneAuthenticatedHttp3RequestAsync(params string[] options)
    {
        using var client = new CompositionHttp3QuicClient();
        var flows = Channel.CreateUnbounded<IDatagramFlow>();
        flows.Writer.TryWrite(client.Flow);
        var seams = new StartTestSeams(new FakeListenerFactory { DatagramFlows = flows });
        var start = await SurlServerComposition.ComposeAsync(
            StartTestSeams.Parse([.. options, "--user", ":t0ken", "--self-signed", "--http3", "https://127.0.0.1:0"]),
            seams.Seams,
            TestContext.CancellationToken);
        await using var serving = start.Serving!;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(30));
        var serve = serving.ServeAsync(StartTestSeams.Outputs(TextWriter.Null), stop.Token);

        await client.GetAsync("/", patience.Token);
        var fields = await client.ResponseFieldsAsync(patience.Token);
        await stop.CancelAsync();
        await serve;

        return [.. fields.Where(field => field.Name != "date").Select(field => $"{field.Name}: {field.Value}")];
    }
}
