using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--resumable-uploads</c> and <c>--resumable-upload-lifetime</c> read into <see cref="SurlCommandLine"/> and their refusals (ADR-0221 decision 2, BL-2726).</summary>
[TestClass]
public sealed class ResumableUploadsOptionTests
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

        Assert.IsFalse(line.ResumableUploads);
        Assert.IsNull(line.ResumableUploadLifetimeSeconds);
    }

    [TestMethod]
    public void ResumableUploads_WithAllowUploads_IsOn()
    {
        var line = Parse("--allow-uploads", "--resumable-uploads", ListenUrl).CommandLine!;

        Assert.IsTrue(line.ResumableUploads);
        Assert.IsNull(line.ResumableUploadLifetimeSeconds);
    }

    [TestMethod]
    public void ResumableUploads_Negated_IsOffAndNeedsNothing()
    {
        Assert.IsFalse(Parse("--resumable-uploads", "--no-resumable-uploads", ListenUrl).CommandLine!.ResumableUploads);
    }

    [TestMethod]
    public void ResumableUploads_WithoutAllowUploads_IsRefused()
    {
        AssertRefused(Parse("--resumable-uploads", ListenUrl), "option resumable-uploads: needs --allow-uploads");
    }

    [TestMethod]
    public void ResumableUploads_InAConfigFileLine_IsRefusedTheSameWay()
    {
        var result = CommandLineParser.Parse(["-K", "cfg", ListenUrl], [], new FakeConfigFileSource(("cfg", "resumable-uploads\n")));

        Assert.IsNotNull(result.Failure);
        StringAssert.Contains(result.Failure.Message, "needs --allow-uploads");
    }

    [TestMethod]
    public void BothOptions_FromAConfigFile_AreRead()
    {
        var source = new FakeConfigFileSource(("cfg", "allow-uploads\nresumable-uploads\nresumable-upload-lifetime = 90\n"));

        var line = CommandLineParser.Parse(["-K", "cfg", ListenUrl], [], source).CommandLine!;

        Assert.IsTrue(line.ResumableUploads);
        Assert.AreEqual(90, line.ResumableUploadLifetimeSeconds);
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("3600", 3600)]
    [DataRow("604800", 604800)]
    public void Lifetime_WithTheOption_IsRead(string given, int seconds)
    {
        var line = Parse("--allow-uploads", "--resumable-uploads", "--resumable-upload-lifetime", given, ListenUrl).CommandLine!;

        Assert.AreEqual(seconds, line.ResumableUploadLifetimeSeconds);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("604801")]
    [DataRow("-5")]
    [DataRow("ten")]
    [DataRow("")]
    public void Lifetime_OutOfRange_IsRefused(string given)
    {
        var result = Parse("--allow-uploads", "--resumable-uploads", "--resumable-upload-lifetime", given, ListenUrl);

        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        StringAssert.Contains(result.Failure.Message, "1 to 604800");
    }

    [TestMethod]
    public void Lifetime_WithoutResumableUploads_IsRefused()
    {
        AssertRefused(
            Parse("--allow-uploads", "--resumable-upload-lifetime", "60", ListenUrl),
            "option resumable-upload-lifetime: needs --resumable-uploads");
    }
}
