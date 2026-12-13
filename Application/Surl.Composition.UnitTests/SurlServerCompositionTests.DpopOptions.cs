using System.Security.Cryptography;
using System.Text;
using Surl.Dpop;
using Surl.Jose;

namespace Surl.Composition;

/// <summary>
/// The options that shape <c>--dpop-required</c> (ADR-0223 decisions 2, 6 and 8, BL-2885) reaching the composed requirement and the HTTP server,
/// over <see cref="FakeListenerFactory"/> and <see cref="StartTestSeams"/>, with no network. Proofs are signed here with the BCL's <see cref="ECDsa"/>.
/// </summary>
public sealed partial class SurlServerCompositionTests
{
    private const string DpopToken = "t0ken";
    private const string Seed = "content:put_file;request_path=/f.txt;contents=a";
    private const string Plain = "--allow-plaintext-auth";

    [TestMethod]
    public void DpopComposition_WithNoShapingOption_UsesTheDefaults()
    {
        var requirement = DpopComposition.Compose(StartTestSeams.Parse("--user", ":t0ken", "--seed", Seed, "--dpop-required", "http://127.0.0.1:0/"), TimeProvider.System)!;

        Assert.AreEqual("ES256 PS256 RS256", requirement.Policy.AlgsParameter);
        Assert.AreEqual(TimeSpan.FromSeconds(300), requirement.Policy.IatWindow);
        Assert.IsNull(requirement.Nonces);
        Assert.IsEmpty(requirement.BoundThumbprints);
    }

    [TestMethod]
    public void DpopComposition_WithEveryShapingOption_HandsThemToTheRequirement()
    {
        var thumbprint = new string('A', 43);
        var requirement = DpopComposition.Compose(
            StartTestSeams.Parse(
                "--user", ":t0ken", "--seed", Seed, "--dpop-required", "--dpop-bind", thumbprint, "--dpop-nonce", "--dpop-nonce-lifetime", "60",
                "--dpop-iat-window", "30", "--dpop-alg", "PS256", "--dpop-alg", "ES256", "--dpop-seed", "7", "http://127.0.0.1:0/"),
            TimeProvider.System)!;

        Assert.AreEqual("ES256 PS256", requirement.Policy.AlgsParameter);
        Assert.AreEqual(TimeSpan.FromSeconds(30), requirement.Policy.IatWindow);
        Assert.AreEqual(TimeSpan.FromSeconds(60), requirement.Nonces!.Lifetime);
        Assert.AreEqual(SeededNonce(7), requirement.Nonces.Current(DpopNonceLabel.ResourceServer));
        CollectionAssert.AreEqual(new[] { thumbprint }, requirement.BoundThumbprints.ToArray());
    }

    [TestMethod]
    public void DpopComposition_WithNonceAndNoSeed_UsesTheDefaultLifetimeAndUnpredictableNonces()
    {
        var requirement = DpopComposition.Compose(StartTestSeams.Parse("--user", ":t0ken", "--seed", Seed, "--dpop-required", "--dpop-nonce", "http://127.0.0.1:0/"), TimeProvider.System)!;

        Assert.AreEqual(TimeSpan.FromSeconds(300), requirement.Nonces!.Lifetime);
        Assert.AreEqual(22, requirement.Nonces.Current(DpopNonceLabel.ResourceServer).Length);
    }

    [TestMethod]
    public void DpopComposition_WriteLooseningWarning_WarnsOnlyForASeedFromInfoUp()
    {
        var seeded = StartTestSeams.Parse("--user", ":t0ken", "--seed", Seed, "--dpop-required", "--dpop-nonce", "--dpop-seed", "7", "http://127.0.0.1:0/");
        var unseeded = StartTestSeams.Parse("--user", ":t0ken", "--seed", Seed, "--dpop-required", "--dpop-nonce", "http://127.0.0.1:0/");
        var quiet = StartTestSeams.Parse("-s", "--user", ":t0ken", "--seed", Seed, "--dpop-required", "--dpop-nonce", "--dpop-seed", "7", "http://127.0.0.1:0/");

        using var log = new StringWriter();
        DpopComposition.WriteLooseningWarning(unseeded, log);
        DpopComposition.WriteLooseningWarning(quiet, log);
        Assert.AreEqual(string.Empty, log.ToString());

        DpopComposition.WriteLooseningWarning(seeded, log);
        Assert.AreEqual("surl: warning: --dpop-seed makes the DPoP nonces predictable" + Environment.NewLine, log.ToString());
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithOneDpopAlgorithm_NamesOnlyItInTheChallenge()
    {
        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(BearerRequest, "--seed", Seed, "--dpop-required", "--dpop-alg", "ES256");

        StringAssert.Contains(reply, "WWW-Authenticate: DPoP error=\"invalid_token\", algs=\"ES256\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithDpopBindToAnotherKey_RefusesAProofByThisKeyAsInvalidToken()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var otherThumbprint = new string('B', 43);

        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(DpopGet(key, "j1", null), Plain, "--seed", Seed, "--dpop-required", "--dpop-bind", otherThumbprint);

        StringAssert.StartsWith(reply, "HTTP/1.1 401 ");
        StringAssert.Contains(reply, "error=\"invalid_token\"");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithDpopBindToThisKey_ServesAProofByIt()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var thumbprint = JsonWebKey.FromEcdsa(key).Thumbprint();

        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(DpopGet(key, "j1", null), Plain, "--seed", Seed, "--dpop-required", "--dpop-bind", thumbprint);

        Assert.DoesNotContain("HTTP/1.1 401 ", reply);
        StringAssert.StartsWith(reply, "HTTP/1.1 200 ");
    }

    [TestMethod]
    public async Task ComposeAsync_HttpWithDpopNonce_AsksForANonceServesTheRetryAndAsksAgainForAStaleOne()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var nonce = SeededNonce(7);
        var pipelined = DpopGet(key, "j1", null, close: false)
            + DpopGet(key, "j2", nonce, close: false)
            + DpopGet(key, "j3", "stale-nonce", close: true);

        var reply = await ReplyToOneAuthenticatedHttpRequestAsync(pipelined, Plain, "--seed", Seed, "--dpop-required", "--dpop-nonce", "--dpop-seed", "7");

        var answers = reply.Split("HTTP/1.1 ", StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(3, answers);
        StringAssert.StartsWith(answers[0], "401 ");
        StringAssert.Contains(answers[0], "DPoP error=\"use_dpop_nonce\"");
        StringAssert.Contains(answers[0], "DPoP-Nonce: " + nonce + "\r\n");
        Assert.DoesNotContain("401 ", answers[1][..4]);
        StringAssert.StartsWith(answers[2], "401 ");
        StringAssert.Contains(answers[2], "DPoP error=\"use_dpop_nonce\"");
    }

    private static string SeededNonce(long seed)
    {
        Span<byte> bytes = stackalloc byte[16];
        new SeededDpopRandom(seed).Fill(DpopNonceLabel.ResourceServer, bytes);

        return Base64Url.Encode(bytes);
    }

    private static string DpopGet(ECDsa key, string jti, string? nonce, bool close = true)
    {
        var iat = new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var ath = Base64Url.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(DpopToken)));
        var claims = $"{{\"jti\":\"{jti}\",\"htm\":\"GET\",\"htu\":\"http://x/f.txt\",\"iat\":{iat},\"ath\":\"{ath}\""
            + (nonce is null ? string.Empty : $",\"nonce\":\"{nonce}\"") + "}";
        var header = "{\"typ\":\"dpop+jwt\",\"alg\":\"ES256\",\"jwk\":" + JsonWebKey.FromEcdsa(key).ToJson() + "}";
        var input = Base64Url.Encode(Encoding.UTF8.GetBytes(header)) + "." + Base64Url.Encode(Encoding.UTF8.GetBytes(claims));
        var signature = key.SignData(Encoding.ASCII.GetBytes(input), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return "GET /f.txt HTTP/1.1\r\nHost: x\r\nAuthorization: DPoP " + DpopToken + "\r\nDPoP: " + input + "." + Base64Url.Encode(signature) + "\r\n"
            + (close ? "Connection: close\r\n" : string.Empty) + "\r\n";
    }
}
