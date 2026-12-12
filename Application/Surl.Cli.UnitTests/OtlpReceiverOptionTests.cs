using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--otlp-receiver</c> and <c>--otlp-path-prefix</c> read into <see cref="SurlCommandLine"/> and their refusals (ADR-0212 decision 2, BL-2646).</summary>
[TestClass]
public sealed class OtlpReceiverOptionTests
{
    private const string ListenUrl = "http://127.0.0.1:0/";

    private static CommandLineParseResult Parse(params string[] options) => CommandLineParser.Parse(options, []);

    private static void AssertRefused(CommandLineParseResult result, string text)
    {
        Assert.IsNotNull(result.Failure, "the line was served");
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(text, result.Failure.Message);
        Assert.IsTrue(result.Failure.FollowedByTryHelpLine);
    }

    [TestMethod]
    public void NoOption_HasTheDefaults()
    {
        var line = Parse(ListenUrl).CommandLine!;

        Assert.IsFalse(line.OtlpReceiver);
        Assert.IsNull(line.OtlpPathPrefix);
    }

    [TestMethod]
    public void Receiver_OnAnHttpListenUrl_IsOn()
    {
        Assert.IsTrue(Parse("--otlp-receiver", ListenUrl).CommandLine!.OtlpReceiver);
        Assert.IsTrue(Parse("--otlp-receiver", "https://127.0.0.1:0/").CommandLine!.OtlpReceiver);
    }

    [TestMethod]
    public void Receiver_AlsoNegated_IsOff()
    {
        Assert.IsFalse(Parse("--otlp-receiver", "--no-otlp-receiver", ListenUrl).CommandLine!.OtlpReceiver);
    }

    [TestMethod]
    public void Receiver_WithoutAListenUrlOfHttp_IsRefused()
    {
        AssertRefused(Parse("--otlp-receiver", "ftp://127.0.0.1:0/"), "option --otlp-receiver: needs an HTTP listen URL");
    }

    [TestMethod]
    [DataRow("/otel", "/otel")]
    [DataRow("/otel/", "/otel")]
    [DataRow("/a/b-c_d.e", "/a/b-c_d.e")]
    [DataRow("/", "")]
    public void Prefix_WithTheReceiver_IsKeptWithoutItsTrailingSlash(string given, string kept)
    {
        var line = Parse("--otlp-receiver", "--otlp-path-prefix", given, ListenUrl).CommandLine!;

        Assert.AreEqual(kept, line.OtlpPathPrefix);
    }

    [TestMethod]
    public void Prefix_OfExactlyTheLimit_IsAccepted()
    {
        var prefix = "/" + new string('a', 127);

        Assert.AreEqual(prefix, Parse("--otlp-receiver", "--otlp-path-prefix", prefix, ListenUrl).CommandLine!.OtlpPathPrefix);
    }

    [TestMethod]
    [DataRow("otel")]
    [DataRow("")]
    [DataRow("/a?b")]
    [DataRow("/a#b")]
    [DataRow("/../a")]
    [DataRow("/a/..")]
    [DataRow("/a%2Fb")]
    [DataRow("/a b")]
    [DataRow("/café")]
    public void Prefix_ThatIsNotAPlainPath_IsRefused(string given)
    {
        AssertRefused(
            Parse("--otlp-receiver", "--otlp-path-prefix", given, ListenUrl),
            "option --otlp-path-prefix: " + OtlpReceiverOptionReader.BadPrefix);
    }

    [TestMethod]
    public void Prefix_PastTheLimit_IsRefused()
    {
        var prefix = "/" + new string('a', 128);

        AssertRefused(
            Parse("--otlp-receiver", "--otlp-path-prefix", prefix, ListenUrl),
            "option --otlp-path-prefix: " + OtlpReceiverOptionReader.BadPrefix);
    }

    [TestMethod]
    public void Prefix_WithoutTheReceiver_IsRefused()
    {
        AssertRefused(Parse("--otlp-path-prefix", "/otel", ListenUrl), "option --otlp-path-prefix: needs --otlp-receiver");
    }

    [TestMethod]
    public void BothOptions_FromAConfigFile_AreRead()
    {
        var source = new TextConfigFileSource("otlp-receiver\notlp-path-prefix = \"/otel\"\n");

        var line = CommandLineParser.Parse(["-K", "otlp.conf", ListenUrl], [], source).CommandLine!;

        Assert.IsTrue(line.OtlpReceiver);
        Assert.AreEqual("/otel", line.OtlpPathPrefix);
    }

    private sealed class TextConfigFileSource(string text) : IConfigFileSource
    {
        public byte[]? Read(string path, int maxByteCount) => System.Text.Encoding.UTF8.GetBytes(text);

        public string IdentityOf(string path) => path;
    }
}
