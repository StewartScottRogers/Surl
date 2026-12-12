using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--compression-dictionary</c> read into <see cref="SurlCommandLine.CompressionDictionaries"/> (ADR-0214 decision 2, BL-2671).</summary>
[TestClass]
public sealed class CompressionDictionaryOptionTests
{
    private const string Url = "http://127.0.0.1:8080/";

    [TestMethod]
    public void Parse_NoOption_HasNoDictionaries() =>
        Assert.IsEmpty(Served(Url).CompressionDictionaries);

    [TestMethod]
    public void Parse_PathAlone_LeavesTheRestUnset()
    {
        var dictionary = Served("--compression-dictionary", "/d.bin", Url).CompressionDictionaries.Single();

        Assert.AreEqual("/d.bin", dictionary.Path);
        Assert.IsNull(dictionary.Match);
        Assert.IsEmpty(dictionary.MatchDestinations);
        Assert.IsNull(dictionary.Id);
    }

    [TestMethod]
    public void Parse_AllThreeKeys_AreReadInAnyOrder()
    {
        var dictionary = Served("--compression-dictionary=/d.bin;id=v1;match-dest=document,script;match=/pages/*", Url).CompressionDictionaries.Single();

        Assert.AreEqual("/pages/*", dictionary.Match);
        CollectionAssert.AreEqual(new[] { "document", "script" }, dictionary.MatchDestinations.ToArray());
        Assert.AreEqual("v1", dictionary.Id);
    }

    [TestMethod]
    public void Parse_PercentEncodedSeparators_AreDecoded()
    {
        var dictionary = Served("--compression-dictionary", "/a%3Bb%3dc%25.bin;id=x%3By%3DZ", Url).CompressionDictionaries.Single();

        Assert.AreEqual("/a;b=c%.bin", dictionary.Path);
        Assert.AreEqual("x;y=Z", dictionary.Id);
    }

    [TestMethod]
    public void Parse_ValueHoldingARawEquals_KeepsIt() =>
        Assert.AreEqual("a=b", Served("--compression-dictionary", "/d.bin;id=a=b", Url).CompressionDictionaries.Single().Id);

    [TestMethod]
    public void Parse_SeveralOptions_AreKeptInOrder()
    {
        var dictionaries = Served("--compression-dictionary", "/a.bin", "--compression-dictionary", "/b.bin", Url).CompressionDictionaries;

        CollectionAssert.AreEqual(new[] { "/a.bin", "/b.bin" }, dictionaries.Select(dictionary => dictionary.Path).ToArray());
    }

    [TestMethod]
    [DataRow(";match=/x", ConfiguredCompressionDictionaryReader.NeedsPath)]
    [DataRow("", ConfiguredCompressionDictionaryReader.NeedsPath)]
    [DataRow("/d.bin;match", ConfiguredCompressionDictionaryReader.NeedsKeyAndValue)]
    [DataRow("/d.bin;=x", ConfiguredCompressionDictionaryReader.NeedsKeyAndValue)]
    [DataRow("/d.bin;id=", ConfiguredCompressionDictionaryReader.NeedsKeyAndValue)]
    [DataRow("/d.bin;", ConfiguredCompressionDictionaryReader.NeedsKeyAndValue)]
    [DataRow("/d.bin;type=raw", ConfiguredCompressionDictionaryReader.UnknownKey)]
    [DataRow("/d.bin;id=a;id=b", ConfiguredCompressionDictionaryReader.KeyGivenTwice)]
    public void Parse_BadItem_IsRefusedExitTwo(string item, string reason)
    {
        var result = CommandLineParser.Parse(["--compression-dictionary", item, Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
        Assert.AreEqual("option --compression-dictionary: " + reason, result.Failure?.Message);
    }

    [TestMethod]
    public void Parse_SamePathTwice_IsRefused()
    {
        var result = CommandLineParser.Parse(["--compression-dictionary", "/d.bin", "--compression-dictionary", "/d.bin;id=x", Url]);

        Assert.AreEqual("option --compression-dictionary: " + ConfiguredCompressionDictionaryReader.PathGivenTwice, result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
    }

    [TestMethod]
    public void Parse_SixteenOptions_AreServed() =>
        Assert.HasCount(16, Served([.. Arguments(16), Url]).CompressionDictionaries);

    [TestMethod]
    public void Parse_SeventeenOptions_IsRefused()
    {
        var result = CommandLineParser.Parse([.. Arguments(17), Url]);

        Assert.AreEqual("option --compression-dictionary: " + ConfiguredCompressionDictionaryReader.TooManyDictionaries, result.Failure?.Message);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
    }

    [TestMethod]
    public void Parse_FromAConfigFile_EqualsTheSameItemOnTheCommandLine()
    {
        var fromFile = CommandLineParser.Parse(["-K", "a.cfg", Url], [], new FakeConfigFileSource(("a.cfg", "compression-dictionary = \"/d.bin;match=/p/*\"\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, fromFile.Outcome, fromFile.Failure?.Message);
        Assert.IsNotNull(fromFile.CommandLine);
        Assert.AreEqual("/p/*", fromFile.CommandLine.CompressionDictionaries.Single().Match);
    }

    [TestMethod]
    public void Option_IsInTheHttpCompressionAndTestingCategoriesOnly()
    {
        var option = CommandLineOptions.All.Single(candidate => candidate.LongName == "compression-dictionary");

        CollectionAssert.AreEqual(new[] { "compression", "http", "testing" }, option.Help.Categories.ToArray());
        Assert.IsNull(option.Help.Explanation);
    }

    [TestMethod]
    public void Read_NullArgument_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ConfiguredCompressionDictionaryReader.Read(null!, out _));

    [TestMethod]
    public void RefuseLatest_NullList_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => ConfiguredCompressionDictionaryReader.RefuseLatest(null!));

    private static IEnumerable<string> Arguments(int count) =>
        Enumerable.Range(0, count).SelectMany(index => new[] { "--compression-dictionary", $"/d{index}.bin" });

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);

        return result.CommandLine;
    }
}
