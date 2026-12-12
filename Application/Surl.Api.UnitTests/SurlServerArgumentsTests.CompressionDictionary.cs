namespace Surl.Api;

// BL-2672: SurlServerOptions.CompressionDictionaries are the --compression-dictionary options (ADR-0214 decision 9).
public sealed partial class SurlServerArgumentsTests
{
    [TestMethod]
    public void Compose_EveryCompressionDictionaryMember_ComposesItsOptionWithTheGrammarEncoded()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.CompressionDictionaries.Add(new SurlCompressionDictionary("/plain.bin"));
        options.CompressionDictionaries.Add(new SurlCompressionDictionary("/d;1=2%.bin", "/pages/*", ["document", "script"], "id;=%x"));
        options.CompressionDictionaries.Add(new SurlCompressionDictionary("/empty.bin", MatchDestinations: []));

        var arguments = SurlServerArguments.Compose(options).ToList();

        var start = arguments.IndexOf("--compression-dictionary");
        CollectionAssert.AreEqual(
            new[]
            {
                "--compression-dictionary", "/plain.bin", "--compression-dictionary",
                "/d%3B1%3D2%25.bin;match=/pages/*;match-dest=document,script;id=id%3B%3D%25x", "--compression-dictionary", "/empty.bin",
            },
            arguments.GetRange(start, 6));
    }

    [TestMethod]
    public void Compose_NoCompressionDictionary_AddsNoWord()
    {
        var arguments = SurlServerArguments.Compose(ApiTestSeams.Options(HttpListenUrl));

        Assert.DoesNotContain("--compression-dictionary", arguments);
    }

    [TestMethod]
    public void ThrowIfMisused_CompressionDictionariesThatAreWellFormed_DoNotThrow()
    {
        var options = ApiTestSeams.Options(HttpListenUrl);
        options.CompressionDictionaries.Add(new SurlCompressionDictionary("/no-destinations.bin"));
        options.CompressionDictionaries.Add(new SurlCompressionDictionary("/with-destinations.bin", MatchDestinations: ["document"]));

        SurlServerArguments.ThrowIfMisused(options);
    }

    [TestMethod]
    public void ThrowIfMisused_ANullEmptyPathOrBadDestinationCompressionDictionary_IsAnArgumentExceptionNamingTheProperty()
    {
        foreach (var dictionary in new SurlCompressionDictionary?[]
        {
            null, new(""), new("/d", MatchDestinations: [""]), new("/d", MatchDestinations: ["a,b"]),
        })
        {
            var options = ApiTestSeams.Options(HttpListenUrl);
            options.CompressionDictionaries.Add(dictionary!);

            var exception = Assert.ThrowsExactly<ArgumentException>(() => SurlServerArguments.ThrowIfMisused(options));

            StringAssert.Contains(exception.Message, nameof(SurlServerOptions.CompressionDictionaries));
        }
    }
}
