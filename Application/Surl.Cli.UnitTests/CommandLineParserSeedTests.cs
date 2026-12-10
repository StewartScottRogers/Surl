using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary><c>--seed</c> read into <see cref="SurlCommandLine.Seeds"/> (ADR-0200 decision 5, BL-2488).</summary>
[TestClass]
public sealed class CommandLineParserSeedTests
{
    private const string Url = "http://127.0.0.1:8080/";

    private const string StoreNameRule = "(lower-case letters, digits and single underscores, starting with a letter)";

    [TestMethod]
    public void Parse_NoSeed_HasNoSeeds() =>
        Assert.IsEmpty(Served(Url).Seeds);

    [TestMethod]
    public void Parse_TwoSeedsOnTheCommandLine_AreKeptInOrderWithTheirArguments()
    {
        var seeds = Served(
            "--seed", "mail:deliver;recipient=a%40example.test;subject=Hi%3Bthere;urgent",
            Url,
            "--seed=content:put_file;path=/a.txt;text=").Seeds;

        Assert.HasCount(2, seeds);
        Assert.AreEqual("mail", seeds[0].Store);
        Assert.AreEqual("deliver", seeds[0].Operation);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("recipient", "a@example.test"), new("subject", "Hi;there"), new("urgent", "true") },
            seeds[0].Arguments.ToArray());
        Assert.AreEqual("content", seeds[1].Store);
        Assert.AreEqual("put_file", seeds[1].Operation);
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("path", "/a.txt"), new("text", string.Empty) },
            seeds[1].Arguments.ToArray());
    }

    [TestMethod]
    public void Parse_ARepeatedArgumentName_IsKeptForStartToRefuse()
    {
        var seed = Served("--seed", "bus:publish;a=1;a=2", Url).Seeds.Single();

        Assert.HasCount(2, seed.Arguments);
    }

    [TestMethod]
    public void Parse_SeedWithNoArguments_HasNone()
    {
        var seed = Served("--seed", "mail:list_mailboxes", Url).Seeds.Single();

        Assert.IsEmpty(seed.Arguments);
    }

    [TestMethod]
    public void Parse_SeedFromAConfigFile_IsReadAfterTheOnesBeforeIt()
    {
        var result = CommandLineParser.Parse(
            ["--seed", "mail:deliver", "-K", "a.cfg", Url], [], new FakeConfigFileSource(("a.cfg", "seed = \"keyspace:set_key;key=k;value=v\"\n")));

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);
        CollectionAssert.AreEqual(new[] { "mail", "keyspace" }, result.CommandLine.Seeds.Select(seed => seed.Store).ToArray());
        CollectionAssert.AreEqual(
            new KeyValuePair<string, string>[] { new("key", "k"), new("value", "v") },
            result.CommandLine.Seeds[1].Arguments.ToArray());
    }

    [TestMethod]
    public void Parse_SeedRefusedInAConfigFile_IsLocated()
    {
        var result = CommandLineParser.Parse(["-K", "a.cfg", Url], [], new FakeConfigFileSource(("a.cfg", "seed = mail\n")));

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.AreEqual("a.cfg:1: option --seed: the item must start with <store>:<operation>", result.Failure?.Message);
    }

    [TestMethod]
    [DataRow("mail", "the item must start with <store>:<operation>")]
    [DataRow(":deliver", "the item must start with <store>:<operation>")]
    [DataRow("mail:", "the operation name is missing")]
    [DataRow("mail:deliver;=x", "an empty argument name")]
    [DataRow("mail:deliver;;a=b", "an empty argument name")]
    [DataRow("mail:deliver;a=%zz", "a malformed percent escape")]
    [DataRow("mail:deliver;%zz=1", "a malformed percent escape")]
    [DataRow("mail:deliver;a=%00", "a control character")]
    [DataRow("mail:deliver;a%0A=1", "a control character")]
    public void Parse_MalformedItem_IsRefusedWithExitCodeTwo(string item, string reason) =>
        AssertOptionRefused(["--seed", item, Url], $"option --seed: {reason}");

    [TestMethod]
    [DataRow("Mail")]
    [DataRow("1mail")]
    [DataRow("my__store")]
    [DataRow("my_")]
    [DataRow("my-store")]
    [DataRow("abcdefghijklmnopqrstuvwxyzabcdefg")]
    public void Parse_InvalidStoreName_IsRefusedWithExitCodeTwo(string store) =>
        AssertOptionRefused(["--seed", $"{store}:deliver", Url], $"option --seed: '{store}' is not a store name {StoreNameRule}");

    [TestMethod]
    public void Parse_ItemPastFourThousandNinetySixCharacters_IsRefused() =>
        AssertOptionRefused(["--seed", "mail:deliver;a=" + new string('x', 4100), Url], "option --seed: the item is longer than 4096 characters");

    [TestMethod]
    public void Parse_StoreNameOfThirtyTwoCharactersWithDigitsAndUnderscores_IsAccepted()
    {
        var seed = Served("--seed", "a1_b2_cdefghijklmnopqrstuvwxyz01:x", Url).Seeds.Single();

        Assert.AreEqual("a1_b2_cdefghijklmnopqrstuvwxyz01", seed.Store);
    }

    [TestMethod]
    public void Parse_NegatedSeed_IsRefused() =>
        AssertOptionRefused(["--no-seed", Url], "option --no-seed: the given option cannot be reversed with a --no- prefix");

    [TestMethod]
    public void Read_NullArgument_Throws() =>
        Assert.Throws<ArgumentNullException>(() => ConfiguredSeedReader.Read(null!, out _));

    private static SurlCommandLine Served(params string[] arguments)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Serve, result.Outcome, result.Failure?.Message);
        Assert.IsNotNull(result.CommandLine);
        return result.CommandLine;
    }

    private static void AssertOptionRefused(string[] arguments, string message)
    {
        var result = CommandLineParser.Parse(arguments);

        Assert.AreEqual(CommandLineOutcome.Refused, result.Outcome);
        Assert.IsNotNull(result.Failure);
        Assert.AreEqual(SurlExitCode.FailedInit, result.Failure.ExitCode);
        Assert.AreEqual(message, result.Failure.Message);
        Assert.IsTrue(result.Failure.FollowedByTryHelpLine);
    }
}
