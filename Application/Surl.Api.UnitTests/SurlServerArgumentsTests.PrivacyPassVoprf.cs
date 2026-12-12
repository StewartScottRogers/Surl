namespace Surl.Api;

// BL-2812: SurlServerOptions.PrivacyPassTypes and PrivacyPassVoprfKey are --privacy-pass-type and --privacy-pass-voprf-key.
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_PrivacyPassTypesAndVoprfKey_ComposeTheirOptionsAndNeverTheKey()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.PrivacyPassIssuer = true;
        options.PrivacyPassVoprfKey = "0a0b";
        options.PrivacyPassTypes.Add(2);
        options.PrivacyPassTypes.Add(1);

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--privacy-pass-voprf-key");
        CollectionAssert.AreEqual(
            new[] { "--privacy-pass-voprf-key", PrivacyPassArguments.VoprfKeyPath, "--privacy-pass-type", "2", "--privacy-pass-type", "1" },
            arguments.GetRange(start, 6));
        Assert.DoesNotContain("0a0b", arguments);
    }

    [TestMethod]
    public void ThrowIfMisused_AnEmptyVoprfKey_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.PrivacyPassVoprfKey = " ";

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.PrivacyPassVoprfKey));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_OnlyAVoprfKey_AnswersItsPathFromMemoryAndTheRestFromTheReader()
    {
        var read = PrivacyPassArguments.ReadStartFileWithKeys(new SurlServerOptions { PrivacyPassVoprfKey = "ab" }, path => [(byte)path.Length]);

        CollectionAssert.AreEqual("ab"u8.ToArray(), read!(PrivacyPassArguments.VoprfKeyPath));
        CollectionAssert.AreEqual(new[] { (byte)PrivacyPassArguments.KeyPath.Length }, read(PrivacyPassArguments.KeyPath));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_AKeyButNoVoprfKey_LeavesTheVoprfPathToTheReader()
    {
        var read = PrivacyPassArguments.ReadStartFileWithKeys(new SurlServerOptions { PrivacyPassKey = "ab" }, path => [(byte)path.Length]);

        CollectionAssert.AreEqual(new[] { (byte)PrivacyPassArguments.VoprfKeyPath.Length }, read!(PrivacyPassArguments.VoprfKeyPath));
    }
}
