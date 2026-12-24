using Surl.Protocol.Abstractions;

namespace Surl.Core;

public sealed partial class FaultPlanTests
{
    private static readonly FaultPoint GetCommand = new(FaultStage.Command) { Scheme = "http", Path = "/orders", Command = "GET" };

    [TestMethod]
    public async Task FindAsync_AResponseCutRule_MatchesOnlyAPointThatCanCutAndSpendsNoTimeElsewhere()
    {
        var plan = new FaultPlan();
        var rule = plan.Add(new FaultRule("x", FaultKind.Drop) { Stage = FaultStage.Command, AfterBytes = 300, Path = "/orders", Times = 1 });

        Assert.IsNull(await plan.FindAsync(GetCommand, CancellationToken.None));
        Assert.AreSame(rule, await plan.FindAsync(GetCommand with { CutsResponseBody = true }, CancellationToken.None));
        Assert.IsNull(await plan.FindAsync(GetCommand with { CutsResponseBody = true }, CancellationToken.None));
    }

    [TestMethod]
    public async Task FindAsync_AnOverrideAnsweringACutWhereNoneCanBeMade_GoesOnToTheNextRule()
    {
        var plan = new FaultPlan();
        plan.AddOverride(
            new FaultOverrideScope(),
            (_, _, _) => ValueTask.FromResult<FaultRule?>(new FaultRule("o", FaultKind.Drop) { Stage = FaultStage.Command, AfterBytes = 1 }));
        var next = plan.Add(new FaultRule("x", FaultKind.Drop) { Stage = FaultStage.Command });

        Assert.AreSame(next, await plan.FindAsync(GetCommand, CancellationToken.None));
        Assert.AreEqual(1, (await plan.FindAsync(GetCommand with { CutsResponseBody = true }, CancellationToken.None))!.AfterBytes);
    }
}
