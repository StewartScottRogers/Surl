using System.ComponentModel;

namespace Surl.Networking;

[TestClass]
public sealed class ServedIntermediateOwnerTests
{
    [TestMethod]
    public void ForThisProcess_Twice_IsThisRunningProcessUnderTwoLeasesIds()
    {
        var one = ServedIntermediateOwner.ForThisProcess();
        var other = ServedIntermediateOwner.ForThisProcess();

        Assert.AreEqual(Environment.ProcessId, one.ProcessId);
        Assert.AreEqual(one.StartTicks, other.StartTicks);
        Assert.AreNotEqual(one.LeasesId, other.LeasesId);
        Assert.IsTrue(ServedIntermediateOwner.IsRunning(one));
    }

    [TestMethod]
    public void IsRunning_TheProcessIdGivenToALaterProcess_IsFalse()
    {
        var owner = ServedIntermediateOwner.ForThisProcess();

        Assert.IsFalse(ServedIntermediateOwner.IsRunning(owner with { StartTicks = owner.StartTicks - 1 }));
    }

    [TestMethod]
    public void IsRunning_NoProcessHasTheId_IsFalse() =>
        Assert.IsFalse(ServedIntermediateOwner.IsRunning(new ServedIntermediateOwner(int.MaxValue, 1, "a")));

    [TestMethod]
    public void IsRunning_TheProcessEndsWhileAsked_IsFalse() =>
        Assert.IsFalse(ServedIntermediateOwner.IsRunning(new ServedIntermediateOwner(1, 1, "a"), _ => throw new InvalidOperationException()));

    [TestMethod]
    public void IsRunning_TheProcessCannotBeAsked_IsTrue() =>
        Assert.IsTrue(ServedIntermediateOwner.IsRunning(new ServedIntermediateOwner(1, 1, "a"), _ => throw new Win32Exception()));
}
