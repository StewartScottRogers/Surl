namespace Surl.Conformance;

[TestClass]
public sealed class PinnedUpstreamCurlOverSshTests
{
    private const string DefectStderr = "curl: (2) Failure establishing ssh session: -8, Unable to exchange encryption keys";

    private static readonly PinnedUpstreamCurlBuild Build =
        new("win-x64", "/curl", "AB", string.Empty, [], UpstreamCurlBuildRole.Reference);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task RunRerunningOnce_TheDefectThenSuccess_RunsTwiceAndReturnsTheSecondResult()
    {
        var success = Exited(0, string.Empty);

        var (result, wasRerun, runs) = await RunAsync("win-x64", Exited(2, DefectStderr), success);

        Assert.AreSame(success, result);
        Assert.IsTrue(wasRerun);
        Assert.AreEqual(2, runs);
    }

    [TestMethod]
    public async Task RunRerunningOnce_TheDefectTwice_IsNotRunAThirdTime()
    {
        var second = Exited(2, DefectStderr);

        var (result, wasRerun, runs) = await RunAsync("win-x64", Exited(2, DefectStderr), second, Exited(0, string.Empty));

        Assert.AreSame(second, result);
        Assert.IsTrue(wasRerun);
        Assert.AreEqual(2, runs);
    }

    [TestMethod]
    [DataRow("win-x64", 0, "")]
    [DataRow("win-x64", 2, "curl: (2) Failure establishing ssh session: -5, Unable to exchange encryption keys")]
    [DataRow("win-x64", 67, DefectStderr)]
    [DataRow("linux-x64", 2, DefectStderr)]
    [DataRow("osx-arm64", 2, DefectStderr)]
    public async Task RunRerunningOnce_AnyOtherResult_RunsOnce(string platform, int exitCode, string standardError)
    {
        var first = Exited(exitCode, standardError);

        var (result, wasRerun, runs) = await RunAsync(platform, first, Exited(0, string.Empty));

        Assert.AreSame(first, result);
        Assert.IsFalse(wasRerun);
        Assert.AreEqual(1, runs);
    }

    private static UpstreamCurlRunResult Exited(int exitCode, string standardError) =>
        UpstreamCurlRunResult.Exited(Build, exitCode, [], standardError);

    private async Task<(UpstreamCurlRunResult Result, bool WasRerun, int Runs)> RunAsync(
        string platform, params UpstreamCurlRunResult[] results)
    {
        var runs = 0;
        var (result, wasRerun) = await PinnedUpstreamCurlOverSsh.RunRerunningOnceOnKeyExchangeDefectAsync(
            TestContext, platform, () => Task.FromResult(results[runs++]));
        return (result, wasRerun, runs);
    }
}
