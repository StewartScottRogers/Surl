namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCasePortRegistryTests
{
    [TestMethod]
    public void Reserve_TwoCases_AreGivenNoNumberInCommon()
    {
        var registry = new UpstreamTestCasePortRegistry(0);

        var first = registry.Reserve(3);
        var second = registry.Reserve(3);

        CollectionAssert.AreEqual(new[] { 20000, 20001, 20002 }, first);
        CollectionAssert.AreEqual(new[] { 20003, 20004, 20005 }, second);
    }

    [TestMethod]
    public void Reserve_PastTheEndOfTheRange_GoesRoundAndSkipsHeldNumbers()
    {
        var registry = new UpstreamTestCasePortRegistry(UpstreamTestCasePortRegistry.PortCount - 1);
        var held = registry.Reserve(2);

        registry.Release([held[0]]);
        var rest = registry.Reserve(UpstreamTestCasePortRegistry.PortCount - 1);

        CollectionAssert.AreEqual(new[] { 29999, 20000 }, held);
        CollectionAssert.DoesNotContain(rest, 20000);
        Assert.AreEqual(29999, rest[^1]);
        Assert.ThrowsExactly<InvalidOperationException>(() => registry.Reserve(1));
    }

    [TestMethod]
    public void Reserve_ByDefault_StaysBelowTheRangesThePlatformsDrawFrom()
    {
        var reserved = new UpstreamTestCasePortRegistry().Reserve(UpstreamTestCasePortRegistry.PortCount);

        Assert.AreEqual(20000, reserved.Min());
        Assert.AreEqual(29999, reserved.Max());
    }

    [TestMethod]
    public void Release_NullPorts_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new UpstreamTestCasePortRegistry().Release(null!));
}
