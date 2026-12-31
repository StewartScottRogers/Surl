namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCaseOtherBuildChoiceTests
{
    private static readonly string[] Builds = ["lacking", "having", "also-having"];

    [TestMethod]
    public void FindBuildThatRunsIt_ReferenceLacksAFeature_ReturnsTheFirstBuildThatRunsTheCase()
    {
        var build = UpstreamTestCaseOtherBuildChoice.FindBuildThatRunsIt(
            "feature-missing:h2c", Builds, name => name == "lacking" ? "feature-missing:h2c" : null);

        Assert.AreEqual("having", build);
    }

    [TestMethod]
    public void FindBuildThatRunsIt_NoOtherBuildRunsTheCase_ReturnsNull()
    {
        var build = UpstreamTestCaseOtherBuildChoice.FindBuildThatRunsIt(
            "feature-missing:!SSPI", Builds, _ => "feature-missing:!SSPI");

        Assert.IsNull(build);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("disabled-upstream")]
    public void FindBuildThatRunsIt_ReferenceRunsTheCaseOrSkipsItForAnotherReason_ReturnsNull(string? reason)
    {
        var build = UpstreamTestCaseOtherBuildChoice.FindBuildThatRunsIt(reason, Builds, _ => null);

        Assert.IsNull(build);
    }
}
