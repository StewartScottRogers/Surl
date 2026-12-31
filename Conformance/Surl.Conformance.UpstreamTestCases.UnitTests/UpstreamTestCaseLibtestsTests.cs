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
}
