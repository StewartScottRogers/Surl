using Surl.Http3;

namespace Surl.Extended.Protocol.Masque;

/// <summary>ADR-0216 decision 3's judgement order: scheme, login, then the path and the method.</summary>
[TestClass]
public sealed class MasqueRequestJudgeTests
{
    private const string Good = UnitTestScriptedAuthentication.GoodAuthorization;

    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    [TestMethod]
    [DataRow("CONNECT", "http", "proxy:443", "/x/", null, "400", null, DisplayName = "Scheme first: 400 before a login or a path")]
    [DataRow("CONNECT", null, "proxy:443", "/x/", null, "400", null, DisplayName = "No scheme (a plain CONNECT)")]
    [DataRow("CONNECT", "https", null, "/x/", null, "400", null, DisplayName = "No authority")]
    [DataRow("CONNECT", "https", "", "/x/", Good, "400", null, DisplayName = "Empty authority")]
    [DataRow("CONNECT", "https", "proxy:443", "/x/", null, "407", null, DisplayName = "Login second: 407 before a bad path")]
    [DataRow("CONNECT", "https", "proxy:443", "/x/", "Basic d3Jvbmc6", "407", null, DisplayName = "A wrong login")]
    [DataRow("CONNECT", "https", "proxy:443", "/x/", Good, "404", "http_request_error", DisplayName = "A path outside both templates")]
    [DataRow("CONNECT", "https", "proxy:443", "/.well-known/masque/udp/h/99999/", Good, "400", "http_request_error", DisplayName = "A malformed variable")]
    [DataRow("CONNECT", "https", "proxy:443", "/.well-known/masque/ip/*/*/", Good, "400", "http_request_error", DisplayName = "connect-udp on the ip path")]
    [DataRow("GET", "https", "proxy:443", "/.well-known/masque/udp/h/53/", Good, "405", "http_request_error", DisplayName = "Another method on a template")]
    [DataRow("GET", "https", "proxy:443", "/.well-known/masque/ip/*/*/", Good, "405", "http_request_error", DisplayName = "Another method on the ip template")]
    [DataRow("GET", "https", "proxy:443", "/", Good, "404", "http_request_error", DisplayName = "Another method outside the templates")]
    [DataRow("GET", "https", "proxy:443", "/.well-known/masque/udp/h/0/", Good, "400", "http_request_error", DisplayName = "Another method on a malformed variable")]
    public async Task JudgeAsync_EachStep_AnswersAsTheOrderSays(string method, string? scheme, string? authority, string path, string? credentials, string status, string? errorType)
    {
        var judge = new MasqueRequestJudge(new MasqueProxyAuthentication(new UnitTestScriptedAuthentication().StartHttpConnection(null), Token), string.Empty);
        List<KeyValuePair<string, string>> fields = credentials is null ? [] : [new("proxy-authorization", credentials)];
        var head = new Http3RequestHead(method, path, authority, fields, null, false) { Scheme = scheme };

        var verdict = await judge.JudgeAsync(head, isConnectUdp: method == "CONNECT", Token);

        Assert.AreEqual(status, verdict.Refusal!.Single(line => line.Name == ":status").Value);
        Assert.AreEqual(errorType, verdict.Refusal!.Where(line => line.Name == "proxy-status").Select(line => line.Value.Split("error=")[1]).SingleOrDefault());
    }

    [TestMethod]
    [DataRow("/.well-known/masque/udp/h/53/", "400", DisplayName = "connect-ip on the udp template")]
    [DataRow("/.well-known/masque/ip/*/x/", "400", DisplayName = "A malformed ip variable")]
    [DataRow("/x/", "404", DisplayName = "A path outside both templates")]
    [DataRow("/.well-known/masque/ip/*/17/", null, DisplayName = "The ip template")]
    public async Task JudgeAsync_ConnectIp_IsJudgedByTheIpTemplate(string path, string? status)
    {
        var judge = new MasqueRequestJudge(new MasqueProxyAuthentication(new UnitTestScriptedAuthentication().StartHttpConnection(null), Token), string.Empty);
        var head = new Http3RequestHead("CONNECT", path, "proxy:443", [new("proxy-authorization", Good)], null, false) { Scheme = "https", Protocol = "connect-ip" };

        var verdict = await judge.JudgeAsync(head, isConnectUdp: false, Token, isConnectIp: true);

        Assert.AreEqual(status, verdict.Refusal?.Single(line => line.Name == ":status").Value);
    }

    [TestMethod]
    public async Task JudgeAsync_ConnectIp_NamesTheTargetAndProtocol()
    {
        var judge = new MasqueRequestJudge(new MasqueProxyAuthentication(new UnitTestScriptedAuthentication().StartHttpConnection(null), Token), string.Empty);
        var head = new Http3RequestHead("CONNECT", "/.well-known/masque/ip/192.0.2.6/17/", "proxy:443", [new("proxy-authorization", Good)], null, false) { Scheme = "https", Protocol = "connect-ip" };

        var verdict = await judge.JudgeAsync(head, isConnectUdp: false, Token, isConnectIp: true);

        Assert.AreEqual("192.0.2.6 17", verdict.Path.TargetText);
    }

    [TestMethod]
    public async Task JudgeAsync_MethodNotAllowed_CarriesAllowConnect()
    {
        var judge = new MasqueRequestJudge(new MasqueProxyAuthentication(new UnitTestScriptedAuthentication(allowAnonymous: true).StartHttpConnection(null), Token), string.Empty);
        var head = new Http3RequestHead("POST", UnitTestMasque.UdpPath, "proxy:443", [], null, false) { Scheme = "https" };

        var verdict = await judge.JudgeAsync(head, isConnectUdp: false, Token);

        Assert.AreEqual("CONNECT", verdict.Refusal!.Single(line => line.Name == "allow").Value);
    }

    [TestMethod]
    public async Task JudgeAsync_ValidConnectUdp_NamesTheTargetAndRefusesNothing()
    {
        var judge = new MasqueRequestJudge(new MasqueProxyAuthentication(new UnitTestScriptedAuthentication().StartHttpConnection(null), Token), string.Empty);
        var head = new Http3RequestHead("CONNECT", UnitTestMasque.UdpPath, "proxy:443", [new("proxy-authorization", Good)], null, false) { Scheme = "https", Protocol = "connect-udp" };

        var verdict = await judge.JudgeAsync(head, isConnectUdp: true, Token);

        Assert.IsNull(verdict.Refusal);
        Assert.AreEqual("127.0.0.1:5353", verdict.Path.TargetText);
    }
}
