using System.Security.Cryptography;
using System.Text;
using Surl.PrivacyPass;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

// BL-2751 (ADR-0224 decision 7): the Privacy Pass issuer and origin through SurlServerOptions, over the fake listener. The key is
// in-memory PEM text the options hold; Surl.Api writes no file.
public sealed partial class SurlServerTests
{
    private const string PrivacyPassHostHeader = "127.0.0.1:49731";

    private const string PrivacyPassIssuerName = "issuer.example";

    private static string NewPrivacyPassKeyPem()
    {
        using var rsa = RSA.Create(2048);

        return rsa.ExportPkcs8PrivateKeyPem();
    }

    private static SurlServerOptions PrivacyPassOptions(string keyPem)
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.RecordExchanges = true;
        options.Files["hello.txt"] = "hello"u8.ToArray();
        options.PrivacyPassIssuer = true;
        options.PrivacyPassIssuerName = PrivacyPassIssuerName;
        options.PrivacyPassKey = keyPem;
        options.RequirePrivateTokenPaths.Add("/hello.txt");

        return options;
    }

    private async Task<string> SendToPrivacyPassServerAsync(ApiTestSeams seams, string requestHead, byte[]? body = null)
    {
        var connection = new FakeConnection([.. Encoding.ASCII.GetBytes(requestHead), .. body ?? []]);
        seams.ListenerFactory.Accept("http", connection);
        await connection.Disposed.WaitAsync(ExchangeTimeLimit, TestContext.CancellationToken);

        return Encoding.Latin1.GetString(connection.WrittenToClient);
    }

    private static string PrivacyPassGet(string authorization = "") =>
        $"GET /hello.txt HTTP/1.1\r\nHost: {PrivacyPassHostHeader}\r\n{authorization}Connection: close\r\n\r\n";

    private static string HeaderValue(string response, string name) =>
        response.Split("\r\n").First(line => line.StartsWith(name + ": ", StringComparison.OrdinalIgnoreCase))[(name.Length + 2)..];

    // Challenge, then a blind token request to the issuer, then the redemption once, then the replay.
    [TestMethod]
    public async Task PrivacyPass_ChallengeIssuanceRedemptionAndReplay_ServesOnceAndRefusesTheReplay()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(PrivacyPassOptions(NewPrivacyPassKeyPem()), seams.Host, TestContext.CancellationToken);

        var challengeResponse = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet());
        var parameters = PrivateTokenHeaders.ReadChallenges(HeaderValue(challengeResponse, "WWW-Authenticate")).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));
        Assert.IsTrue(TokenKey.TryDecode(parameters.TokenKey, out var tokenKey));
        var requester = new PrivacyPassTokenRequester(new CryptographicPrivacyPassRandom());
        var pending = requester.BeginIssuance(challenge!, tokenKey!);
        var requestBytes = pending.Request.Encode();
        var issuance = await SendToPrivacyPassServerAsync(
            seams,
            $"POST {PrivacyPassIssuerPath} HTTP/1.1\r\nHost: {PrivacyPassHostHeader}\r\nContent-Type: application/private-token-request\r\n"
            + $"Content-Length: {requestBytes.Length}\r\nConnection: close\r\n\r\n",
            requestBytes);
        var responseBody = Encoding.Latin1.GetBytes(issuance[(issuance.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]);
        Assert.IsTrue(requester.TryFinishIssuance(pending, responseBody, out var token));
        var authorization = $"Authorization: {PrivateTokenHeaders.FormatAuthorization(token!)}\r\n";
        var redeemed = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));
        var replayed = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));

        StringAssert.StartsWith(challengeResponse, "HTTP/1.1 401");
        StringAssert.StartsWith(issuance, "HTTP/1.1 200");
        StringAssert.Contains(issuance, "application/private-token-response");
        StringAssert.StartsWith(redeemed, "HTTP/1.1 200");
        StringAssert.EndsWith(redeemed, "hello");
        StringAssert.StartsWith(replayed, "HTTP/1.1 401");
        Assert.HasCount(4, server.Exchanges);
    }

    private const string PrivacyPassIssuerPath = "/privacy-pass/token-request";

    // The store's mint_token stands in for the blind exchange: the token it mints is accepted once for the host it names.
    [TestMethod]
    public async Task PrivacyPass_AMintedToken_IsAcceptedOnceListedAsSpentAndAcceptedAgainAfterForgettingIt()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(PrivacyPassOptions(NewPrivacyPassKeyPem()), seams.Host, TestContext.CancellationToken);
        var token = TestContext.CancellationToken;
        var minted = await server.RunStoreOperationAsync(
            new StoreName("privacy_pass"),
            "mint_token",
            StoreArguments(("path", StoreArgumentValue.Text("/hello.txt")), ("host", StoreArgumentValue.Text(PrivacyPassHostHeader))),
            token);
        var authorization = $"Authorization: {minted.Json.GetProperty("authorization").GetString()}\r\n";

        var first = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));
        var second = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));
        var spent = await server.RunStoreOperationAsync(new StoreName("privacy_pass"), "list_spent", StoreArguments(), token);
        var nonce = spent.Json.GetProperty("spent")[0].GetProperty("nonce").GetString()!;
        await server.RunStoreOperationAsync(new StoreName("privacy_pass"), "forget_spent", StoreArguments(("nonce", StoreArgumentValue.Text(nonce))), token);
        var third = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));

        StringAssert.StartsWith(first, "HTTP/1.1 200");
        StringAssert.StartsWith(second, "HTTP/1.1 401");
        StringAssert.StartsWith(third, "HTTP/1.1 200");
    }

    [TestMethod]
    public async Task PrivacyPassKey_Given_MakesTheSameKeyIdEveryStartAndAnotherKeyAnotherId()
    {
        var keyPem = NewPrivacyPassKeyPem();

        var first = await ReadKeyIdAsync(keyPem);
        var second = await ReadKeyIdAsync(keyPem);
        var other = await ReadKeyIdAsync(NewPrivacyPassKeyPem());

        Assert.AreEqual(64, first.Length);
        Assert.AreEqual(first, second);
        Assert.AreNotEqual(first, other);
    }

    private async Task<string> ReadKeyIdAsync(string keyPem)
    {
        await using var server = await SurlServer.StartAsync(PrivacyPassOptions(keyPem), new ApiTestSeams().Host, TestContext.CancellationToken);
        var readKey = await server.RunStoreOperationAsync(new StoreName("privacy_pass"), "read_key", StoreArguments(), TestContext.CancellationToken);

        return readKey.Json.GetProperty("key_id").GetString()!;
    }

    [TestMethod]
    public async Task PrivacyPassKey_NotAKey_RefusesTheStartNamingTheInMemoryFileAndNotTheKey()
    {
        var options = PrivacyPassOptions("not-a-key-zzzz");

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.CouldNotReadFile, exception.ExitCode);
        StringAssert.Contains(exception.Message, PrivacyPassArguments.KeyPath);
        Assert.DoesNotContain("not-a-key", exception.Message);
    }

    [TestMethod]
    public async Task PrivacyPassSeed_Set_WarnsOnLogWithoutTheSeedsKey()
    {
        var log = new StringWriter();
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.PrivacyPassIssuer = true;
        options.PrivacyPassSeed = 7;
        options.Log = log;

        await using var server = await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken);

        StringAssert.Contains(log.ToString(), "--privacy-pass-seed");
    }

    [TestMethod]
    public async Task PrivacyPassIssuerPath_WithoutTheIssuer_IsSurlsRefusal()
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.PrivacyPassIssuerPath = "/tokens";

        var exception = await Assert.ThrowsExactlyAsync<SurlServerStartException>(
            () => SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(SurlExitCode.FailedInit, exception.ExitCode);
    }

    [TestMethod]
    public async Task PrivacyPassTokenKey_GivenAsPublicKeyText_ChallengesWithThatKey()
    {
        var keyPem = NewPrivacyPassKeyPem();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(keyPem);
        var seams = new ApiTestSeams();
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.PrivacyPassTokenKey = rsa.ExportSubjectPublicKeyInfoPem();
        options.PrivacyPassIssuerName = PrivacyPassIssuerName;
        options.RequirePrivateTokenPaths.Add("/hello.txt");
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);

        var response = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet());

        StringAssert.StartsWith(response, "HTTP/1.1 401");
        StringAssert.Contains(response, "token-key=\"");
    }
}
