namespace Surl.Api;

// BL-2682: the SurlServerOptions.Ohttp* members are the --ohttp-* options (ADR-0215 decision 7).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_EveryOhttpMember_ComposesItsOption()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OhttpGatewayPath = "/gateway";
        options.OhttpRelays.Add(new SurlObliviousRelay("/relay-a", "http://127.0.0.1:8081/gateway"));
        options.OhttpRelays.Add(new SurlObliviousRelay("/relay-b", "https://gateway.test/g"));
        options.OhttpKey = "00112233";
        options.OhttpSeed = 9;
        options.OhttpRelayInsecure = true;

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--ohttp-gateway");
        CollectionAssert.AreEqual(
            new[]
            {
                "--ohttp-gateway", "/gateway", "--ohttp-relay", "/relay-a=http://127.0.0.1:8081/gateway", "--ohttp-relay",
                "/relay-b=https://gateway.test/g", "--ohttp-key", ObliviousHttpArguments.KeyPath, "--ohttp-seed", "9", "--ohttp-relay-insecure",
            },
            arguments.GetRange(start, 11));
        Assert.DoesNotContain("00112233", arguments);
    }

    [TestMethod]
    public void Compose_NoOhttpMember_AddsNoOhttpWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.DoesNotContain(word => word.StartsWith("--ohttp", StringComparison.Ordinal), arguments);
    }

    [TestMethod]
    public void ThrowIfMisused_AnEmptyOhttpKey_IsAnArgumentExceptionNamingTheProperty()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.OhttpKey = " ";

        var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

        StringAssert.Contains(exception.Message, nameof(SurlServerOptions.OhttpKey));
    }

    [TestMethod]
    public void ThrowIfMisused_ANullOrHalfNullOhttpRelay_IsAnArgumentException()
    {
        foreach (var relay in new SurlObliviousRelay?[] { null, new(null!, "http://127.0.0.1:1/g"), new("/r", null!) })
        {
            var options = ApiTestSeams.Options(HttpListenUrl);
            options.OhttpRelays.Add(relay!);

            var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

            StringAssert.Contains(exception.Message, nameof(SurlServerOptions.OhttpRelays));
        }
    }

    [TestMethod]
    public void ReadOhttpStartFileWithKey_AnswersOnlyTheKeyPathFromMemory()
    {
        var read = ObliviousHttpArguments.ReadStartFileWithKey(new SurlServerOptions { OhttpKey = "ab12" }, path => [(byte)path.Length]);

        CollectionAssert.AreEqual("ab12"u8.ToArray(), read!(ObliviousHttpArguments.KeyPath));
        CollectionAssert.AreEqual(new byte[] { 5 }, read("other"));
    }

    [TestMethod]
    public void ReadOhttpStartFileWithKey_NoKey_LeavesTheReaderUntouched()
    {
        Func<string, byte[]> reader = _ => [];

        Assert.AreSame(reader, ObliviousHttpArguments.ReadStartFileWithKey(new SurlServerOptions(), reader));
    }

    [TestMethod]
    public void ReadOhttpStartFileWithKey_AKeyAndNoHostReader_ReadsOtherPathsFromTheDisk()
    {
        var read = ObliviousHttpArguments.ReadStartFileWithKey(new SurlServerOptions { OhttpKey = "ab" }, null);

        Assert.ThrowsExactly<FileNotFoundException>(() => read!("surl-api-no-such-file-" + Guid.NewGuid().ToString("N")));
    }
}
