namespace Surl.Conformance.UpstreamTestCases;

[TestClass]
public sealed class UpstreamTestCasePortRegistryTests
{
    [TestMethod]
    public void TryHold_TwoCasesDrawTheSamePort_SecondIsRefusedAndHoldsNothing()
    {
        var registry = new UpstreamTestCasePortRegistry();
        Assert.IsTrue(registry.TryHold([4000, 4001]));

        var second = registry.TryHold([4005, 4001]);

        Assert.IsFalse(second);
        Assert.IsTrue(registry.TryHold([4005]));
    }

    [TestMethod]
    public void TryHold_PortZero_IsIgnored()
    {
        var registry = new UpstreamTestCasePortRegistry();

        Assert.IsTrue(registry.TryHold([0, 4000]));
        Assert.IsTrue(registry.TryHold([0, 4001]));
    }

    [TestMethod]
    public void Release_HeldPorts_LetsALaterCaseHoldThem()
    {
        var registry = new UpstreamTestCasePortRegistry();
        registry.TryHold([4000]);

        registry.Release([4000]);

        Assert.IsTrue(registry.TryHold([4000]));
    }

    [TestMethod]
    public void NullPorts_Throw()
    {
        var registry = new UpstreamTestCasePortRegistry();

        Assert.ThrowsExactly<ArgumentNullException>(() => registry.TryHold(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => registry.Release(null!));
    }
}
