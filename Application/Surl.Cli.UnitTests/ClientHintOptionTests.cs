using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--accept-ch</c>, <c>--critical-ch</c> and <c>--vary</c> read into the command line (ADR-0226, BL-2774).</summary>
[TestClass]
public sealed class ClientHintOptionTests
{
    private const string Url = "http://127.0.0.1:8080/";

    [TestMethod]
    public void Parse_NoClientHintOption_HasNone()
    {
        var commandLine = Served(Url);

        Assert.IsEmpty(commandLine.AcceptClientHints);
        Assert.IsEmpty(commandLine.CriticalClientHints);
        Assert.IsEmpty(commandLine.ClientHintVariants);
    }

    [TestMethod]
    public void Parse_AcceptCh_ReadsPatternAndTrimmedHintsDroppingRepeatsWithoutCase()
    {
        var item = Served("--accept-ch", "/a/*= Sec-CH-UA ,\tsec-ch-ua,Save-Data", Url).AcceptClientHints.Single();

        Assert.AreEqual("/a/*", item.PathPattern);
        CollectionAssert.AreEqual(new[] { "Sec-CH-UA", "Save-Data" }, item.Hints.ToArray());
    }

    [TestMethod]
    public void Parse_RepeatedAcceptCh_AreKeptInOrder()
    {
        var items = Served("--accept-ch", "*=A", "--accept-ch=/x=B", Url).AcceptClientHints;

        CollectionAssert.AreEqual(new[] { "*", "/x" }, items.Select(item => item.PathPattern).ToArray());
    }

    [TestMethod]
    public void Parse_CriticalChNamedByAnAcceptChWithTheSamePattern_IsRead()
    {
        var commandLine = Served("--critical-ch", "/=sec-ch-ua", "--accept-ch", "/=Sec-CH-UA,Save-Data", Url);

        Assert.AreEqual("sec-ch-ua", commandLine.CriticalClientHints.Single().Hints.Single());
    }

    [TestMethod]
    public void Parse_Vary_ReadsEveryPartAndAddsTheLeadingSlash()
    {
        var rule = Served("--vary", "/=Sec-CH-UA-Mobile: ?1 =mobile.html", Url).ClientHintVariants.Single();

        Assert.AreEqual(new ConfiguredClientHintVariant("/", "Sec-CH-UA-Mobile", "?1", "/mobile.html"), rule);
    }

    [TestMethod]
    public void Parse_VaryValueHoldingEquals_SplitsTheFileAtTheLastEquals()
    {
        var rule = Served("--vary", "*=Sec-CH-UA:*v=\"99\"*=/m/x.html", Url).ClientHintVariants.Single();

        Assert.AreEqual("*v=\"99\"*", rule.ValuePattern);
        Assert.AreEqual("/m/x.html", rule.File);
    }

    [TestMethod]
    public void Parse_VaryWithEmptyValue_IsRead() =>
        Assert.AreEqual(string.Empty, Served("--vary", "*=X-T:=a.html", Url).ClientHintVariants.Single().ValuePattern);

    [TestMethod]
    public void Parse_ClientHintsFromAConfigFile_EqualTheSameItemsOnTheCommandLine()
    {
        var fromFile = CommandLineParser.Parse(
            ["-K", "a.cfg", Url],
            [],
            new FakeConfigFileSource(("a.cfg", "accept-ch = \"/=Save-Data\"\ncritical-ch = \"/=Save-Data\"\nvary = \"/=Save-Data:on=lite.html\"\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, fromFile.Outcome, fromFile.Failure?.Message);
        Assert.AreEqual("Save-Data", fromFile.CommandLine!.AcceptClientHints.Single().Hints.Single());
        Assert.AreEqual("/lite.html", fromFile.CommandLine.ClientHintVariants.Single().File);
    }

    [TestMethod]
    [DataRow("--accept-ch", "noequals", "needs <pattern>=<hint>[,<hint>...]")]
    [DataRow("--critical-ch", "noequals", "needs <pattern>=<hint>[,<hint>...]")]
    [DataRow("--accept-ch", "a.txt=A", "the path pattern must be * or start with /")]
    [DataRow("--accept-ch", "*=", "the hint name must be letters, digits and - only")]
    [DataRow("--accept-ch", "*=A,,B", "the hint name must be letters, digits and - only")]
    [DataRow("--accept-ch", "*=Bad Name", "the hint name must be letters, digits and - only")]
    [DataRow("--critical-ch", "*=Bad:Name", "the hint name must be letters, digits and - only")]
    [DataRow("--vary", "noequals", "needs <pattern>=<Field>:<value>=<file>")]
    [DataRow("--vary", "*=Field=file.html", "needs <pattern>=<Field>:<value>=<file>")]
    [DataRow("--vary", "*=Field:value", "needs <pattern>=<Field>:<value>=<file>")]
    [DataRow("--vary", "a=F:v=f.html", "the path pattern must be * or start with /")]
    [DataRow("--vary", "*=:v=f.html", "the field name must be letters, digits and - only")]
    [DataRow("--vary", "*=Bad Field:v=f.html", "the field name must be letters, digits and - only")]
    [DataRow("--vary", "*=Authorization:v=f.html", "the field Authorization cannot select a file")]
    [DataRow("--vary", "*=cookie:v=f.html", "the field cookie cannot select a file")]
    [DataRow("--vary", "*=F:v=", "the file name must be a path in the served folder")]
    [DataRow("--vary", "*=F:v=../f.html", "the file name must be a path in the served folder")]
    [DataRow("--vary", "*=F:v=a/./f.html", "the file name must be a path in the served folder")]
    [DataRow("--vary", "*=F:v=a\\f.html", "the file name must be a path in the served folder")]
    [DataRow("--vary", "*=F:v=a\rb.html", "the file name must be a path in the served folder")]
    [DataRow("--vary", "*=F:v=a\nb.html", "the file name must be a path in the served folder")]
    [DataRow("--vary", "*=F:v=a\0b.html", "the file name must be a path in the served folder")]
    public void Parse_BadItem_IsRefusedExitTwoWithItsText(string option, string item, string reason)
    {
        var result = CommandLineParser.Parse([option, item, Url]);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
        Assert.AreEqual($"option {option}: {reason}", result.Failure?.Message);
    }

    [TestMethod]
    public void Parse_CriticalChNoAcceptChNames_IsRefusedNamingTheHintOnly()
    {
        var result = CommandLineParser.Parse(["--critical-ch", "/secret=Save-Data", "--accept-ch", "/other=Save-Data", Url]);

        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure?.ExitCode);
        Assert.AreEqual("option --critical-ch: the hint Save-Data is not in an --accept-ch item with the same pattern", result.Failure?.Message);
    }

    [TestMethod]
    public void Parse_CriticalChWithNoAcceptCh_IsRefused()
    {
        var result = CommandLineParser.Parse(["--critical-ch", "*=A", Url]);

        Assert.AreEqual("option --critical-ch: the hint A is not in an --accept-ch item with the same pattern", result.Failure?.Message);
    }

    [TestMethod]
    public void Parse_ItemPastTheLengthLimit_IsRefused()
    {
        foreach (var (option, item) in new[] { ("--accept-ch", "*=" + new string('a', 4100)), ("--vary", "*=F:v=" + new string('a', 4100)) })
        {
            var result = CommandLineParser.Parse([option, item, Url]);

            Assert.AreEqual($"option {option}: the item is too long", result.Failure?.Message);
        }
    }

    [TestMethod]
    public void Parse_ThirtyTwoHints_AreReadAndThirtyThreeRefused()
    {
        string Item(int count) => "*=" + string.Join(',', Enumerable.Range(0, count).Select(index => "H" + index));

        Assert.HasCount(32, Served("--accept-ch", Item(32), Url).AcceptClientHints.Single().Hints);
        Assert.AreEqual("option --accept-ch: no more than 32 hints", CommandLineParser.Parse(["--accept-ch", Item(33), Url]).Failure?.Message);
    }

    [TestMethod]
    public void Parse_VaryValueOf256Bytes_IsReadAndOf257Refused()
    {
        Assert.AreEqual(256, Served("--vary", "*=F:" + new string('v', 256) + "=f.html", Url).ClientHintVariants.Single().ValuePattern.Length);
        Assert.AreEqual(
            "option --vary: the value is too long",
            CommandLineParser.Parse(["--vary", "*=F:" + new string('v', 257) + "=f.html", Url]).Failure?.Message);
    }

    [TestMethod]
    public void Parse_SixtyFourItemsOfEachOption_AreServedAndTheSixtyFifthRefused()
    {
        foreach (var (option, make, refusal) in new (string, Func<int, string>, string)[]
        {
            ("--accept-ch", index => $"/{index}=A", "no more than 64 items"),
            ("--critical-ch", index => $"/{index}=A", "no more than 64 items"),
            ("--vary", index => $"/{index}=F:v=f.html", "no more than 64 rules"),
        })
        {
            var accepts = option == "--critical-ch" ? Items("--accept-ch", 64, make) : [];
            var fine = CommandLineParser.Parse([.. accepts, .. Items(option, 64, make), Url]);
            var tooMany = CommandLineParser.Parse([.. accepts, .. Items(option, 65, make), Url]);

            Assert.AreEqual(CommandLineOutcome.Serve, fine.Outcome, fine.Failure?.Message);
            Assert.AreEqual($"option {option}: {refusal}", tooMany.Failure?.Message);
        }
    }

    [TestMethod]
    public void Read_RefusedItems_GiveEmptyPlaceholders()
    {
        Assert.IsNotNull(ClientHintOptionReader.ReadHeader("nope", out var header));
        Assert.IsNotNull(ClientHintOptionReader.ReadVariant("nope", out var variant));
        Assert.AreEqual(string.Empty, header.PathPattern);
        Assert.AreEqual(string.Empty, variant.File);
    }

    [TestMethod]
    public void Read_NullArgument_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ClientHintOptionReader.ReadHeader(null!, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => ClientHintOptionReader.ReadVariant(null!, out _));
    }

    private static IEnumerable<string> Items(string option, int count, Func<int, string> make) =>
        Enumerable.Range(0, count).SelectMany(index => new[] { option, make(index) });

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);
        return result.CommandLine;
    }
}
