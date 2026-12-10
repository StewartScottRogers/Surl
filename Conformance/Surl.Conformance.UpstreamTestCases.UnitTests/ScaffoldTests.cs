namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class ScaffoldTests
{
    [TestMethod]
    public void TestProject_IsBuiltAndRun_BesideItsEmptyLibrary()
    {
        Assert.IsTrue(typeof(ScaffoldTests).Assembly.GetName().Name!.EndsWith(".UnitTests", StringComparison.Ordinal));
    }
}
