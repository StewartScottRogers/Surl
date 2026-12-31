using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>The login of ADR-0216 decision 3: <c>Proxy-Authorization</c> judged as <c>Authorization</c>, one-stream mechanisms only.</summary>
[TestClass]
public sealed class MasqueProxyAuthenticationTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    public async Task JudgeAsync_GoodProxyCredentials_ProceedAsAuthorizationWithTheAuthorityAsUri()
    {
        var policy = new UnitTestScriptedAuthentication();

        var refusal = await Judge(policy, ("proxy-authorization", UnitTestScriptedAuthentication.GoodAuthorization));

        Assert.IsNull(refusal);
        var request = policy.Requests.Single();
        Assert.AreEqual("CONNECT", request.Method);
        Assert.AreEqual("proxy.example:443", request.Target);
        Assert.IsTrue(request.IsWrite);
        Assert.AreEqual(UnitTestScriptedAuthentication.GoodAuthorization, request.Fields.Single(field => field.Key == "authorization").Value);
        Assert.IsFalse(request.Fields.Any(field => field.Key == "proxy-authorization"));
    }

    [TestMethod]
    [DataRow(UnitTestScriptedAuthentication.GoodAuthorization, null)]
    [DataRow("Basic d3Jvbmc6d3Jvbmc=", "407")]
    [DataRow(UnitTestScriptedAuthentication.ForbiddenAuthorization, "403")]
    [DataRow("NTLM TlRMTVNTUAAB", "407")]
    [DataRow(null, "407")]
    public async Task JudgeAsync_PolicyThatAnswersAfterAYield_IsJudgedTheSame(string? credentials, string? status)
    {
        var policy = new UnitTestScriptedAuthentication { CompletesAsynchronously = true };

        var refusal = credentials is null ? await Judge(policy) : await Judge(policy, ("proxy-authorization", credentials));

        Assert.AreEqual(status, refusal?.Single(line => line.Name == ":status").Value);
    }

    [TestMethod]
    public async Task JudgeAsync_NoAuthority_JudgesAnEmptyDigestUri()
    {
        var policy = new UnitTestScriptedAuthentication();
        var head = new Http3RequestHead("CONNECT", UnitTestMasque.UdpPath, null, [], null, false);

        _ = await new MasqueProxyAuthentication(policy.StartHttpConnection(null), Token).JudgeAsync(head, Token);

        Assert.AreEqual(string.Empty, policy.Requests.Single().Target);
    }

    [TestMethod]
    public async Task JudgeAsync_AnOriginsAuthorization_IsNotTheProxysLogin()
    {
        var policy = new UnitTestScriptedAuthentication();

        var refusal = await Judge(policy, ("authorization", UnitTestScriptedAuthentication.GoodAuthorization));

        Assert.AreEqual("407", refusal!.Single(line => line.Name == ":status").Value);
        Assert.IsFalse(policy.Requests.Single().Fields.Any(field => field.Key == "authorization"));
    }

    [TestMethod]
    public async Task JudgeAsync_NoCredentials_Is407WithEachChallengeButNtlmAndNegotiate()
    {
        var refusal = await Judge(new UnitTestScriptedAuthentication());

        CollectionAssert.AreEqual(
            new[] { ":status=407", "proxy-authenticate=Basic realm=\"surl\"" },
            refusal!.Select(line => $"{line.Name}={line.Value}").ToArray());
    }

    [TestMethod]
    public async Task JudgeAsync_ForbiddenCredentials_Is403()
    {
        var refusal = await Judge(new UnitTestScriptedAuthentication(), ("proxy-authorization", UnitTestScriptedAuthentication.ForbiddenAuthorization));

        CollectionAssert.AreEqual(new[] { ":status=403" }, refusal!.Select(line => $"{line.Name}={line.Value}").ToArray());
    }

    [TestMethod]
    public async Task JudgeAsync_NoCredentialsWithAnonymousAllowed_Proceeds()
    {
        var refusal = await Judge(new UnitTestScriptedAuthentication(allowAnonymous: true));

        Assert.IsNull(refusal);
    }

    [TestMethod]
    [DataRow("NTLM TlRMTVNTUAAB")]
    [DataRow("negotiate YIIB")]
    public async Task JudgeAsync_ConnectionBoundCredentials_AreNeverJudgedAndAre407(string credentials)
    {
        var policy = new UnitTestScriptedAuthentication();

        var refusal = await Judge(policy, ("proxy-authorization", credentials));

        Assert.AreEqual("407", refusal!.Single(line => line.Name == ":status").Value);
        Assert.IsFalse(refusal!.Any(line => line.Value.StartsWith("NTLM", StringComparison.Ordinal) || line.Value.StartsWith("Negotiate", StringComparison.Ordinal)));
        Assert.IsFalse(policy.Requests.Single().Fields.Any(field => field.Key == "authorization"));
    }

    private async Task<Surl.Qpack.QpackFieldLine[]?> Judge(UnitTestScriptedAuthentication policy, params (string Name, string Value)[] fields)
    {
        var head = new Http3RequestHead("CONNECT", UnitTestMasque.UdpPath, "proxy.example:443", [.. fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value))], null, false);
        return (await new MasqueProxyAuthentication(policy.StartHttpConnection(null), Token).JudgeAsync(head, Token)).Refusal;
    }
}
