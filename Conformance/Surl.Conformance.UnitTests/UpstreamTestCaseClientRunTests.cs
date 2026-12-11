namespace Surl.Conformance;

[TestClass]
public sealed class UpstreamTestCaseClientRunTests
{
    [TestMethod]
    public void From_UpstreamRun_CarriesItsExitCodeOutputAndError()
    {
        var run = UpstreamCurlRunResult.Exited(PinnedUpstreamCurl.ReferencePins()[0], 7, [1, 2], "e");

        var clientRun = UpstreamTestCaseClientRun.From(run);

        Assert.AreEqual(7, clientRun.ExitCode);
        Assert.IsFalse(clientRun.TimedOut);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, clientRun.StandardOutput);
        Assert.AreEqual("e", clientRun.StandardError);
    }

    [TestMethod]
    public void From_NullRun_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => UpstreamTestCaseClientRun.From((UpstreamCurlRunResult)null!));
    }
}
