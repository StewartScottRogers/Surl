namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseDebugBuildCasesTests
{
    [TestMethod]
    public void UsesDebugBuild_NullCase_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseDebugBuildCases.UsesDebugBuild(null!, debugBuildPinned: true));
    }

    [TestMethod]
    [DataRow("<features>\nDebug\n</features>\n")]
    [DataRow("<features>\nhttp/2\nDebug\n</features>\n")]
    [DataRow("<features>\nTrackMemory\n</features>\n")]
    public void UsesDebugBuild_CaseListingDebugOnAPlatformThatPinsOne_IsTrue(string client)
    {
        Assert.IsTrue(UpstreamTestCaseDebugBuildCases.UsesDebugBuild(Case(client), debugBuildPinned: true));
    }

    [TestMethod]
    public void UsesDebugBuild_CaseListingDebugOnAPlatformWithoutOne_IsFalse()
    {
        Assert.IsFalse(UpstreamTestCaseDebugBuildCases.UsesDebugBuild(Case("<features>\nDebug\n</features>\n"), debugBuildPinned: false));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<features>\nhttp/2\n</features>\n")]
    [DataRow("<features>\n!Debug\n</features>\n")]
    [DataRow("<features>\n!TrackMemory\n</features>\n")]
    public void UsesDebugBuild_CaseNotListingDebug_IsFalse(string client)
    {
        Assert.IsFalse(UpstreamTestCaseDebugBuildCases.UsesDebugBuild(Case(client), debugBuildPinned: true));
    }

    [TestMethod]
    public void UsesDebugBuild_CaseWithoutAClientSection_IsFalse()
    {
        var testCase = UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes("<testcase>\n<info>\n</info>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());

        Assert.IsFalse(UpstreamTestCaseDebugBuildCases.UsesDebugBuild(testCase, debugBuildPinned: true));
    }

    private static UpstreamTestCase Case(string client) =>
        UpstreamTestCaseParser.Parse(
            UpstreamTestCaseText.Bytes($"<testcase>\n<client>\n{client}</client>\n</testcase>\n"),
            UpstreamTestCaseText.Environment());
}
