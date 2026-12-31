namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseLibtestsTests
{

    [TestMethod]
    [DataRow("lib%TESTNUMBER", 2402, "lib2402")]
    [DataRow("lib2405", 2407, "lib2405")]
    [DataRow("", 2407, "")]
    public void ProgramName_ReadsTheToolWithItsTestNumber(string tool, int number, string expected)
    {
        var testCase = UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes($"<testcase>\n<client>\n<server>\nhttp\n</server>\n<tool>\n{tool}\n</tool>\n<command>\nx\n</command>\n</client>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());

        Assert.AreEqual(expected, UpstreamTestCaseLibtests.ProgramName(testCase, number));
    }

    [TestMethod]
    public void ProgramName_NoToolPart_IsEmpty()
    {
        var testCase = UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes("<testcase>\n<client>\n<server>\nhttp\n</server>\n<command>\nx\n</command>\n</client>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());

        Assert.AreEqual(string.Empty, UpstreamTestCaseLibtests.ProgramName(testCase, 2402));
    }

    [TestMethod]
    public void ProgramName_ToolLinesAllBlank_IsEmpty()
    {
        var testCase = UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes("<testcase>\n<client>\n<server>\nhttp\n</server>\n<tool>\n   \n\t\n</tool>\n<command>\nx\n</command>\n</client>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());

        Assert.AreEqual(string.Empty, UpstreamTestCaseLibtests.ProgramName(testCase, 2402));
    }

    [TestMethod]
    public void ProgramName_NullCase_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseLibtests.ProgramName(null!, 1));
    }

    [TestMethod]
    [DataRow("lib505", true)]
    [DataRow("tool1394", false)]
    [DataRow("unit1300", false)]
    [DataRow("", false)]
    public void IsLibtestProgram_IsTrueOnlyForALibProgram(string programName, bool expected)
    {
        Assert.AreEqual(expected, UpstreamTestCaseLibtests.IsLibtestProgram(programName));
    }

    [TestMethod]
    public void IsLibtestProgram_NullName_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseLibtests.IsLibtestProgram(null!));
    }

    [TestMethod]
    public void LibTestNotBuilt_NamesTheProgram()
    {
        Assert.AreEqual("libtest-not-built:lib2402", UpstreamTestCaseSkipReasons.LibTestNotBuilt("lib2402"));
    }

    [TestMethod]
    [DataRow("%LIBTESTS lib%TESTNUMBER check\n", "lib%TESTNUMBER", true)]
    [DataRow("%LIBTESTS lib%TESTNUMBER check\n", "lib1960", true)]
    [DataRow("%LIBTESTS lib%TESTNUMBER check\n", "lib518", false)]
    [DataRow("%LIBTESTS lib%TESTNUMBER check\n", "", false)]
    [DataRow("%LIBTESTS lib%TESTNUMBER other\n", "lib%TESTNUMBER", false)]
    [DataRow("%LIBTESTS lib%TESTNUMBER check\nx\n", "lib%TESTNUMBER", false)]
    [DataRow("", "lib%TESTNUMBER", false)]
    public void IsCheckPrecheck_IsOnlyTheCasesOwnProgramAskedToCheck(string precheck, string tool, bool expected) =>
        Assert.AreEqual(expected, UpstreamTestCaseLibtests.IsCheckPrecheck(1960, CheckCase(precheck, tool)));

    [TestMethod]
    [DataRow(518)]
    [DataRow(537)]
    [DataRow(678)]
    [DataRow(1960)]
    public void IsCheckPrecheck_ImportedLibtestCaseWithAPrecheck_IsTrueAndRunnableOnLinuxX64(int number)
    {
        var (selector, testCase) = UnitTestImportedCases.For("linux-x64", number);

        Assert.IsTrue(UpstreamTestCaseLibtests.IsCheckPrecheck(number, testCase));
        Assert.AreNotEqual(
            UpstreamTestCaseSkipReasons.Precheck,
            new UpstreamTestCaseSelector(UpstreamTestCaseSelectionRulesWithLibtests()).FindSkipReason(number, testCase));
    }

    [TestMethod]
    [DataRow("", 0, null)]
    [DataRow("too few descriptors\r\nmore\n", 0, "precheck:too few descriptors")]
    [DataRow("too few descriptors\n", 1, "precheck:too few descriptors")]
    [DataRow("", 1, "precheck:precheck command error")]
    [DataRow("", null, "precheck:precheck command error")]
    public void FindCheckSkip_ReadsTheRunAsRuntestsReadsAPrecheckCommand(string output, int? exitCode, string? reason)
    {
        var result = UpstreamTestCaseLibtests.FindCheckSkip(518, new UpstreamTestCaseClientRun(exitCode, UpstreamTestCaseText.Bytes(output), string.Empty));

        Assert.AreEqual(reason, result?.Reason);
        CollectionAssert.AreEqual(new[] { "check" }, UpstreamTestCaseLibtests.CheckArguments.ToArray());
    }

    private static UpstreamTestCaseSelectionRules UpstreamTestCaseSelectionRulesWithLibtests() =>
        UpstreamTestCaseSelectionRules.ForBuild(
            UpstreamCurlBuildPins.Parse(File.ReadAllText(Path.Combine(PinnedUpstreamCurl.RepositoryRoot(), UpstreamCurlBuildPins.FileName)))
                .Single(pin => pin.Platform == "linux-x64" && pin.Kind == UpstreamCurlBuildKind.Curl && pin.Features.Contains("Debug")),
            new HashSet<int>(),
            new HashSet<int>()) with
        { Libtests = UpstreamLibtestAvailability.Present };

    private static UpstreamTestCase CheckCase(string precheck, string tool) => UpstreamTestCaseParser.Parse(
        UpstreamTestCaseText.Bytes($"<testcase>\n<client>\n<server>\nhttp\n</server>\n<precheck>\n{precheck}</precheck>\n<tool>\n{tool}\n</tool>\n</client>\n</testcase>\n"),
        UpstreamTestCaseText.Environment());
}
