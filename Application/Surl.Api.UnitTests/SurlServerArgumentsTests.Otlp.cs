namespace Surl.Api;

// BL-2647: SurlServerOptions.OtlpReceiver and OtlpPathPrefix are --otlp-receiver and --otlp-path-prefix (ADR-0212 decision 10).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Parse_OtlpReceiverAndPrefix_ComposesWhatTheOptionsCompose()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OtlpReceiver = true;
        options.OtlpPathPrefix = "/otel";

        var actual = AssertComposesAsSurl(options, HttpListenUrl, "--otlp-receiver", "--otlp-path-prefix", "/otel");

        Assert.IsTrue(actual.OtlpReceiver);
        Assert.AreEqual("/otel", actual.OtlpPathPrefix);
    }

    [TestMethod]
    public void Compose_NoOtlpMember_AddsNoOtlpWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.IsFalse(arguments.Any(word => word.StartsWith("--otlp", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ThrowIfMisused_ReceiverWithoutAPrefix_IsAccepted()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OtlpReceiver = true;

        SurlServerArguments.ThrowIfMisused(options);
    }

    [TestMethod]
    [DataRow("otel")]
    [DataRow("/a?b")]
    [DataRow("/a/../b")]
    [DataRow("/a%20b")]
    public void ThrowIfMisused_APrefixTheOptionRefuses_IsAnArgumentExceptionNamingTheProperty(string prefix)
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OtlpReceiver = true;
        options.OtlpPathPrefix = prefix;

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.OtlpPathPrefix));
    }

    [TestMethod]
    public void ThrowIfMisused_APrefixWithoutTheReceiver_IsAnArgumentException()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OtlpPathPrefix = "/otel";

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.OtlpReceiver));
    }
}
