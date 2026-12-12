using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Surl.Api;

// BL-2889: a reset forgets every remembered DPoP jti, so a proof sent before the reset is taken again (ADR-0223 decision 7).
public sealed partial class SurlServerTests
{
    private const string DpopToken = "t0ken";

    [TestMethod]
    public async Task ResetAsync_AfterADpopProofWasUsed_TakesTheSameProofAgain()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(DpopOptions(), seams.Host, TestContext.CancellationToken);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = DpopGet(DpopProof(key));
        StringAssert.StartsWith(await ServeAsync(seams, "http", request), "HTTP/1.1 200 OK\r\n");
        var replayed = await ServeAsync(seams, "http", request);

        await server.ResetAsync(TestContext.CancellationToken);

        var afterReset = await ServeAsync(seams, "http", request);
        StringAssert.StartsWith(replayed, "HTTP/1.1 401 ");
        StringAssert.Contains(replayed, "error=\"invalid_dpop_proof\"");
        StringAssert.StartsWith(afterReset, "HTTP/1.1 200 OK\r\n");
    }

    [TestMethod]
    public async Task ResetAsync_NamingOnlyTheDpopStore_TakesTheSameProofAgain()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(DpopOptions(), seams.Host, TestContext.CancellationToken);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = DpopGet(DpopProof(key));
        await ServeAsync(seams, "http", request);

        await server.ResetAsync([new Surl.Protocol.Abstractions.StoreName("dpop")], TestContext.CancellationToken);

        StringAssert.StartsWith(await ServeAsync(seams, "http", request), "HTTP/1.1 200 OK\r\n");
    }

    // BL-2823: the dpop store lists the remembered proof, forgetting it lets the same proof in again, and each judgment is a dpop event of Surl.Api.
    [TestMethod]
    public async Task DpopStore_AProofListedThenForgotten_IsRefusedWhenReplayedThenTakenAgainWithEventsForEach()
    {
        var seams = new ApiTestSeams();
        var options = DpopOptions();
        options.RecordExchanges = true;
        await using var server = await SurlServer.StartAsync(options, seams.Host, TestContext.CancellationToken);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = DpopGet(DpopProof(key));
        var store = new Surl.Protocol.Abstractions.StoreName("dpop");
        await ServeAsync(seams, "http", request);
        var replayed = await ServeAsync(seams, "http", request);

        var listed = await server.RunStoreOperationAsync(store, "list_proofs", StoreArguments(), TestContext.CancellationToken);
        var hash = listed.Json.GetProperty("proofs")[0].GetProperty("jti_hash").GetString()!;
        await server.RunStoreOperationAsync(store, "forget_proof", StoreArguments(("jti_hash", Surl.Protocol.Abstractions.StoreArgumentValue.Text(hash))), TestContext.CancellationToken);
        var again = await ServeAsync(seams, "http", request);

        StringAssert.Contains(replayed, "error=\"invalid_dpop_proof\"");
        StringAssert.StartsWith(again, "HTTP/1.1 200 OK\r\n");
        var actions = server.FindEvents(new SurlEventQuery { Kind = SurlEventKind.Dpop }).Cast<Surl.Protocol.Abstractions.DpopEvent>().Select(published => (published.Action, published.Reason)).ToArray();
        CollectionAssert.AreEqual(
            new[] { (Surl.Protocol.Abstractions.DpopEvent.ProofAccepted, string.Empty), (Surl.Protocol.Abstractions.DpopEvent.ProofRefused, "jti-replayed"), (Surl.Protocol.Abstractions.DpopEvent.ProofAccepted, string.Empty) },
            actions);
    }

    private static SurlServerOptions DpopOptions()
    {
        var options = BearerOptions(false);
        options.Accounts.Add(new SurlAccount(string.Empty, DpopToken));
        options.AdditionalArguments.Add("--dpop-required");

        return options;
    }

    private static string DpopGet(string proof) =>
        $"GET /hello.txt HTTP/1.1\r\nHost: 127.0.0.1:{FakeListenerFactory.BoundPort}\r\n"
        + $"Authorization: DPoP {DpopToken}\r\nDPoP: {proof}\r\nConnection: close\r\n\r\n";

    private static string DpopProof(ECDsa key)
    {
        var point = key.ExportParameters(false).Q;
        var jwk = $"{{\"kty\":\"EC\",\"crv\":\"P-256\",\"x\":\"{Base64Url.EncodeToString(point.X!)}\",\"y\":\"{Base64Url.EncodeToString(point.Y!)}\"}}";
        var claims = $"{{\"jti\":\"jti-1\",\"htm\":\"GET\",\"htu\":\"http://127.0.0.1:{FakeListenerFactory.BoundPort}/hello.txt\","
            + $"\"iat\":{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},"
            + $"\"ath\":\"{Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(DpopToken)))}\"}}";
        var header = $"{{\"typ\":\"dpop+jwt\",\"alg\":\"ES256\",\"jwk\":{jwk}}}";
        var input = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.EncodeToString(Encoding.UTF8.GetBytes(claims));
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return input + "." + Base64Url.EncodeToString(signature);
    }
}
