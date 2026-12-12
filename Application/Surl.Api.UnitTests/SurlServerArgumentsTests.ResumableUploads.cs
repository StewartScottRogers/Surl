namespace Surl.Api;

// BL-2727: SurlServerOptions.ResumableUploads and ResumableUploadLifetimeSeconds are --resumable-uploads and --resumable-upload-lifetime (ADR-0221).
public sealed partial class SurlServerArgumentsTests
{
    private static SurlServerOptions ResumableOptions()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.AllowUploads = true;
        options.ResumableUploads = true;
        return options;
    }

    [TestMethod]
    public void Parse_ResumableUploadsAndLifetime_ComposesWhatTheOptionsCompose()
    {
        var options = ResumableOptions();
        options.ResumableUploadLifetimeSeconds = 90;

        var actual = AssertComposesAsSurl(
            options, HttpListenUrl, "--allow-uploads", "--resumable-uploads", "--resumable-upload-lifetime", "90");

        Assert.IsTrue(actual.ResumableUploads);
        Assert.AreEqual(90, actual.ResumableUploadLifetimeSeconds);
    }

    [TestMethod]
    public void Compose_NoResumableMember_AddsNoResumableWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.IsFalse(arguments.Any(word => word.StartsWith("--resumable", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ThrowIfMisused_ResumableUploadsWithAllowUploadsAndNoLifetime_IsAccepted()
    {
        SurlServerArguments.ThrowIfMisused(ResumableOptions());
    }

    [TestMethod]
    public void ThrowIfMisused_ResumableUploadsWithoutAllowUploads_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ResumableOptions();
        options.AllowUploads = false;

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.ResumableUploads));
    }

    [TestMethod]
    public void ThrowIfMisused_ALifetimeWithoutResumableUploads_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.ResumableUploadLifetimeSeconds = 60;

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.ResumableUploadLifetimeSeconds));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(604801)]
    public void ThrowIfMisused_ALifetimeOutsideOneToSevenDays_IsAnArgumentExceptionNamingTheProperty(int seconds)
    {
        var options = ResumableOptions();
        options.ResumableUploadLifetimeSeconds = seconds;

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.ResumableUploadLifetimeSeconds));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(604800)]
    public void ThrowIfMisused_ALifetimeAtEitherEnd_IsAccepted(int seconds)
    {
        var options = ResumableOptions();
        options.ResumableUploadLifetimeSeconds = seconds;

        SurlServerArguments.ThrowIfMisused(options);
    }
}
