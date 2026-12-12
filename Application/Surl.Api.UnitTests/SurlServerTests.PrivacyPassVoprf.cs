using System.Text;
using Surl.PrivacyPass;

namespace Surl.Api;

// BL-2812 (ADR-0224): token type 1 (private verification) through SurlServerOptions.PrivacyPassTypes and PrivacyPassVoprfKey, over the fake listener.
public sealed partial class SurlServerTests
{
    private static SurlServerOptions PrivacyPassTypeOneOptions()
    {
        var options = ApiTestSeams.Options("http://127.0.0.1:0");
        options.AllowAnonymous = true;
        options.RecordExchanges = true;
        options.Files["hello.txt"] = "hello"u8.ToArray();
        options.PrivacyPassIssuer = true;
        options.PrivacyPassIssuerName = PrivacyPassIssuerName;
        options.PrivacyPassTypes.Add(1);
        options.PrivacyPassVoprfKey = new string('0', 94) + "07";
        options.RequirePrivateTokenPaths.Add("/hello.txt");

        return options;
    }

    [TestMethod]
    public async Task PrivacyPass_TypeOneChallengeIssuanceRedemptionAndReplay_ServesOnceAndRefusesTheReplay()
    {
        var seams = new ApiTestSeams();
        await using var server = await SurlServer.StartAsync(PrivacyPassTypeOneOptions(), seams.Host, TestContext.CancellationToken);

        var challengeResponse = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet());
        var parameters = PrivateTokenHeaders.ReadChallenges(HeaderValue(challengeResponse, "WWW-Authenticate")).Single();
        Assert.IsTrue(TokenChallenge.TryParse(parameters.ChallengeBytes, out var challenge));
        Assert.IsTrue(VoprfTokenKey.TryDecode(parameters.TokenKey, out var tokenKey));
        var requester = new PrivacyPassTokenRequester(new CryptographicPrivacyPassRandom());
        var pending = requester.BeginVoprfIssuance(challenge!, tokenKey!);
        var requestBytes = pending.Request.Encode();
        var issuance = await SendToPrivacyPassServerAsync(
            seams,
            $"POST {PrivacyPassIssuerPath} HTTP/1.1\r\nHost: {PrivacyPassHostHeader}\r\nContent-Type: application/private-token-request\r\n"
            + $"Content-Length: {requestBytes.Length}\r\nConnection: close\r\n\r\n",
            requestBytes);
        var responseBody = Encoding.Latin1.GetBytes(issuance[(issuance.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]);
        Assert.IsTrue(requester.TryFinishVoprfIssuance(pending, responseBody, out var token));
        var authorization = $"Authorization: {PrivateTokenHeaders.FormatAuthorization(token!)}\r\n";
        var redeemed = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));
        var replayed = await SendToPrivacyPassServerAsync(seams, PrivacyPassGet(authorization));

        StringAssert.StartsWith(challengeResponse, "HTTP/1.1 401");
        StringAssert.StartsWith(issuance, "HTTP/1.1 200");
        StringAssert.StartsWith(redeemed, "HTTP/1.1 200");
        StringAssert.EndsWith(redeemed, "hello");
        StringAssert.StartsWith(replayed, "HTTP/1.1 401");
        Assert.HasCount(4, server.Exchanges);
    }
}
