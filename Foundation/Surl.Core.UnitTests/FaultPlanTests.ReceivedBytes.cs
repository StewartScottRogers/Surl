using Surl.Protocol.Abstractions;

namespace Surl.Core;

public sealed partial class FaultPlanTests
{
    private static readonly FaultPoint PatchCommand = new(FaultStage.Command) { Scheme = "http", Command = "PATCH" };

    [TestMethod]
    public void StageOf_DropAfterReceivedBytes_IsCommandWithoutAStage()
    {
        Assert.AreEqual(FaultStage.Command, FaultPlan.StageOf(new FaultRule("x", FaultKind.Drop) { AfterReceivedBytes = 5 }));
    }

    [TestMethod]
    public async Task FindAsync_AfterReceivedBytesRule_MatchesOnlyAPointThatReadsTheRequestBody()
    {
        var plan = new FaultPlan();
        var rule = plan.Add(new FaultRule("x", FaultKind.Drop) { AfterReceivedBytes = 600, Command = "patch", Times = 1 });

        Assert.IsNull(await plan.FindAsync(PatchCommand, CancellationToken.None));
        Assert.AreSame(rule, await plan.FindAsync(PatchCommand with { ReadsRequestBody = true }, CancellationToken.None));
        Assert.IsNull(await plan.FindAsync(PatchCommand with { ReadsRequestBody = true }, CancellationToken.None));
    }

    [TestMethod]
    public async Task FindAsync_RuleWithoutAfterReceivedBytes_MatchesAPointThatReadsTheRequestBody()
    {
        var plan = new FaultPlan();
        var rule = plan.Add(new FaultRule("x", FaultKind.Drop) { Stage = FaultStage.Command });

        Assert.AreSame(rule, await plan.FindAsync(PatchCommand with { ReadsRequestBody = true }, CancellationToken.None));
    }

    [TestMethod]
    public void Add_NegativeAfterReceivedBytes_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new FaultPlan().Add(new FaultRule("x", FaultKind.Drop) { AfterReceivedBytes = -1 }));
    }

    [TestMethod]
    public void Add_AfterReceivedBytesOfZero_IsAccepted()
    {
        Assert.AreEqual(0L, new FaultPlan().Add(new FaultRule("x", FaultKind.Drop) { AfterReceivedBytes = 0 }).AfterReceivedBytes);
    }

    [TestMethod]
    public void Add_AfterReceivedBytesOnAnotherKind_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new FaultPlan().Add(new FaultRule("x", FaultKind.Delay) { AfterReceivedBytes = 1, DelayMilliseconds = 1, Stage = FaultStage.Command }));
    }

    [TestMethod]
    public void Add_AfterReceivedBytesWithAfterBytes_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new FaultPlan().Add(new FaultRule("x", FaultKind.Drop) { AfterReceivedBytes = 1, AfterBytes = 1 }));
    }

    [TestMethod]
    public void Add_AfterReceivedBytesAtAccept_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(
            () => new FaultPlan().Add(new FaultRule("x", FaultKind.Drop) { AfterReceivedBytes = 1, Stage = FaultStage.Accept }));
    }
}
