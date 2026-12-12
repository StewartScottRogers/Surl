namespace Surl.Api;

// BL-2735: the SurlServerOptions.Odoh* members are the --odoh-* options (ADR-0222 decision 6).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_EveryOdohMember_ComposesItsOption()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OdohTarget = true;
        options.OdohProxy = true;
        options.OdohKey = "00";
        options.OdohSeed = 9;
        options.OdohProxyInsecure = true;

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--odoh-target");
        CollectionAssert.AreEqual(
            new[] { "--odoh-target", "--odoh-proxy", "--odoh-key", ObliviousDohArguments.KeyPath, "--odoh-seed", "9", "--odoh-proxy-insecure" },
            arguments.GetRange(start, 7));
    }

    [TestMethod]
    public void Compose_NoOdohMember_AddsNoOdohWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.DoesNotContain(word => word.StartsWith("--odoh", StringComparison.Ordinal), arguments);
    }

    [TestMethod]
    public void ThrowIfMisused_AnEmptyOdohKey_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OdohKey = " ";

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, "OdohKey");
    }

    [TestMethod]
    public void ReadStartFileWithKey_AnswersOnlyTheKeyPathFromMemory()
    {
        var options = new SurlServerOptions { OdohKey = "ab12" };

        var read = ObliviousDohArguments.ReadStartFileWithKey(options, path => [(byte)path.Length]);

        CollectionAssert.AreEqual("ab12"u8.ToArray(), read!(ObliviousDohArguments.KeyPath));
        CollectionAssert.AreEqual(new byte[] { 5 }, read("other"));
    }

    [TestMethod]
    public void ReadStartFileWithKey_NoKey_LeavesTheReaderUntouched()
    {
        Func<string, byte[]> reader = _ => [];

        Assert.AreSame(reader, ObliviousDohArguments.ReadStartFileWithKey(new SurlServerOptions(), reader));
    }

    [TestMethod]
    public void ReadStartFileWithKey_AKeyAndNoHostReader_ReadsOtherPathsFromTheDisk()
    {
        var read = ObliviousDohArguments.ReadStartFileWithKey(new SurlServerOptions { OdohKey = "ab" }, null);

        Assert.ThrowsExactly<FileNotFoundException>(() => read!("surl-api-no-such-file-" + Guid.NewGuid().ToString("N")));
    }
}
