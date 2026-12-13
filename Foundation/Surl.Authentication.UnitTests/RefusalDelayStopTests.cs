using Surl.Protocol.Abstractions;

namespace Surl.Authentication;

/// <summary>
/// <see cref="RefusalDelayStop"/> ending a login-refusal delay at once, on a clock that never moves (BL-2818).
/// </summary>
[TestClass]
public sealed class RefusalDelayStopTests
{
    private static readonly HttpCredentialCheck Refused = new(HttpCredentialOutcome.Refused, null, []);

    // Only a hang guard: the tests wait on the clock's timer-created signal, never on elapsed time, so a loaded runner
    // (BL-2909) cannot trip it; it is far above any normal run.
    private const int HangGuardMilliseconds = 30_000;

    private readonly ManualTimeProvider clock = new();

    private AuthenticationPolicy CreateRefusingPolicy() =>
        PolicyFixture.Create(
            PolicyFixture.AliceAndToken,
            clock,
            httpMethods: new ScriptedHttpAuthenticationMethod(AuthenticationMethod.Digest, ["Digest realm=\"surl\""], Refused));

    [TestMethod]
    [Timeout(HangGuardMilliseconds)]
    public async Task Stop_WhileARefusalDelayWaits_EndsItAndTheRefusalIsStillAnswered()
    {
        var policy = CreateRefusingPolicy();
        var judgement = policy.StartHttpConnection(null).JudgeAsync(PolicyFixture.Get("Digest x"), CancellationToken.None).AsTask();
        await clock.FirstTimerCreated;
        Assert.IsFalse(judgement.IsCompleted);

        policy.Settings.RefusalDelayStop.Stop();
        var verdict = await judgement;

        Assert.AreEqual(HttpAuthenticationOutcome.Challenge, verdict.Outcome);
    }

    [TestMethod]
    [Timeout(HangGuardMilliseconds)]
    public async Task Stop_BeforeARefusalDelayStarts_EndsItAtOnce()
    {
        var policy = CreateRefusingPolicy();
        policy.Settings.RefusalDelayStop.Stop();

        var verdict = await policy.StartHttpConnection(null).JudgeAsync(PolicyFixture.Get("Digest x"), CancellationToken.None);

        Assert.AreEqual(HttpAuthenticationOutcome.Challenge, verdict.Outcome);
    }

    [TestMethod]
    [Timeout(HangGuardMilliseconds)]
    public async Task CancellationToken_CancelledWhileARefusalDelayWaits_StillThrows()
    {
        var policy = CreateRefusingPolicy();
        using var cancellation = new CancellationTokenSource();
        var judgement = policy.StartHttpConnection(null).JudgeAsync(PolicyFixture.Get("Digest x"), cancellation.Token).AsTask();

        await clock.FirstTimerCreated;
        await cancellation.CancelAsync();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => judgement);
    }
}
