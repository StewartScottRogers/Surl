namespace Surl.Api;

// BL-2751: the SurlServerOptions.PrivacyPass* and RequirePrivateTokenPaths members are the --privacy-pass-* and --require-private-token options (ADR-0224 decision 7).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_EveryPrivacyPassMember_ComposesItsOption()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.PrivacyPassIssuer = true;
        options.PrivacyPassIssuerPath = "/tokens";
        options.PrivacyPassIssuerName = "issuer.example";
        options.PrivacyPassKey = "pem";
        options.PrivacyPassTokenKey = "pub";
        options.PrivacyPassSeed = 9;
        options.RequirePrivateTokenPaths.Add("/a");
        options.RequirePrivateTokenPaths.Add("/b/");

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--privacy-pass-issuer");
        CollectionAssert.AreEqual(
            new[]
            {
                "--privacy-pass-issuer", "--privacy-pass-issuer-path", "/tokens", "--privacy-pass-issuer-name", "issuer.example",
                "--privacy-pass-key", PrivacyPassArguments.KeyPath, "--privacy-pass-token-key", PrivacyPassArguments.TokenKeyPath,
                "--privacy-pass-seed", "9", "--require-private-token", "/a", "--require-private-token", "/b/",
            },
            arguments.GetRange(start, 15));
        Assert.DoesNotContain("pem", arguments);
        Assert.DoesNotContain("pub", arguments);
    }

    [TestMethod]
    public void Compose_NoPrivacyPassMember_AddsNoPrivacyPassWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.DoesNotContain(word => word.Contains("private-token", StringComparison.Ordinal) || word.StartsWith("--privacy-pass", StringComparison.Ordinal), arguments);
    }

    [TestMethod]
    [DataRow(nameof(SurlServerOptions.PrivacyPassKey))]
    [DataRow(nameof(SurlServerOptions.PrivacyPassTokenKey))]
    public void ThrowIfMisused_AnEmptyPrivacyPassKey_IsAnArgumentExceptionNamingTheProperty(string property)
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        if (property == nameof(SurlServerOptions.PrivacyPassKey))
        {
            options.PrivacyPassKey = " ";
        }
        else
        {
            options.PrivacyPassTokenKey = string.Empty;
        }

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, property);
    }

    [TestMethod]
    public void ThrowIfMisused_ANullRequirePrivateTokenPath_IsAnArgumentException()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.RequirePrivateTokenPaths.Add(null!);

        Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_AnswersOnlyTheTwoKeyPathsFromMemory()
    {
        var options = new SurlServerOptions { PrivacyPassKey = "ab12", PrivacyPassTokenKey = "cd34" };

        var read = PrivacyPassArguments.ReadStartFileWithKeys(options, path => [(byte)path.Length]);

        CollectionAssert.AreEqual("ab12"u8.ToArray(), read!(PrivacyPassArguments.KeyPath));
        CollectionAssert.AreEqual("cd34"u8.ToArray(), read(PrivacyPassArguments.TokenKeyPath));
        CollectionAssert.AreEqual(new byte[] { 5 }, read("other"));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_OnlyOneKey_LeavesTheOtherPathToTheReader()
    {
        var onlyKey = PrivacyPassArguments.ReadStartFileWithKeys(new SurlServerOptions { PrivacyPassKey = "ab" }, path => [(byte)path.Length]);
        var onlyTokenKey = PrivacyPassArguments.ReadStartFileWithKeys(new SurlServerOptions { PrivacyPassTokenKey = "cd" }, path => [(byte)path.Length]);

        CollectionAssert.AreEqual(new[] { (byte)PrivacyPassArguments.TokenKeyPath.Length }, onlyKey!(PrivacyPassArguments.TokenKeyPath));
        CollectionAssert.AreEqual(new[] { (byte)PrivacyPassArguments.KeyPath.Length }, onlyTokenKey!(PrivacyPassArguments.KeyPath));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_NoKey_LeavesTheReaderUntouched()
    {
        Func<string, byte[]> reader = _ => [];

        Assert.AreSame(reader, PrivacyPassArguments.ReadStartFileWithKeys(new SurlServerOptions(), reader));
    }

    [TestMethod]
    public void ReadStartFileWithKeys_AKeyAndNoHostReader_ReadsOtherPathsFromTheDisk()
    {
        var read = PrivacyPassArguments.ReadStartFileWithKeys(new SurlServerOptions { PrivacyPassKey = "ab" }, null);

        Assert.ThrowsExactly<FileNotFoundException>(() => read!("surl-api-no-such-file-" + Guid.NewGuid().ToString("N")));
    }
}
