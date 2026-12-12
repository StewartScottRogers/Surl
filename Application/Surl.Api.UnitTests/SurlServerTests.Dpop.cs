namespace Surl.Api;

// BL-2742: SurlServerOptions.DpopRequired takes a token only as a DPoP proof's partner, and refuses a replayed proof (ADR-0223 decision 8).
public sealed partial class SurlServerTests
{
    private static SurlServerOptions DpopRequiredOptions()
    {
        var options = BearerOptions(false);
        options.Accounts.Add(new SurlAccount(string.Empty, DpopToken));
        options.DpopRequired = true;

        return options;
    }

    [TestMethod]
    public async Task DpopRequired_AValidProofThenItsReplay_IsServedThenRefusedAsInvalidDpopProof()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(DpopRequiredOptions(), seams.Host, TestContext.CancellationToken);
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var request = DpopGet(DpopProof(key));

        var served = await ServeAsync(seams, "http", request);
        var replayed = await ServeAsync(seams, "http", request);

        StringAssert.StartsWith(served, "HTTP/1.1 200 OK\r\n");
        StringAssert.StartsWith(replayed, "HTTP/1.1 401 ");
        StringAssert.Contains(replayed, "error=\"invalid_dpop_proof\"");
    }

    [TestMethod]
    public async Task DpopRequired_ABearerToken_IsRefusedWithADpopChallenge()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(DpopRequiredOptions(), seams.Host, TestContext.CancellationToken);

        var answer = await ServeAsync(
            seams, "http", $"GET /hello.txt HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\nAuthorization: Bearer {DpopToken}\r\nConnection: close\r\n\r\n");

        StringAssert.StartsWith(answer, "HTTP/1.1 401 ");
        StringAssert.Contains(answer, "WWW-Authenticate: DPoP");
    }

    [TestMethod]
    public async Task DpopRequired_WithNoTokenToTake_RefusesTheStartWithSurlsText()
    {
        var options = BearerOptions(false);
        options.DpopRequired = true;

        var refused = await Assert.ThrowsAsync<SurlServerStartException>(
            async () => await SurlServer.StartAsync(options, new ApiTestSeams().Host, TestContext.CancellationToken));

        Assert.AreEqual(Surl.Protocol.Abstractions.SurlExitCode.FailedInit, refused.ExitCode);
        StringAssert.Contains(refused.Message, "--dpop-required");
    }
}
