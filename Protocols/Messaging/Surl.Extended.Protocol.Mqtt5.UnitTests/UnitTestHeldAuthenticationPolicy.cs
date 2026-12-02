using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Mqtt5.UnitTests;

/// <summary>
/// A fake <see cref="IAuthenticationPolicy"/> whose password login check stays waiting until the
/// test calls <see cref="Answer"/> or <see cref="GiveUp"/>, or until the check's token cancels it,
/// as a failed login's delay or a slow account source would.
/// </summary>
/// <param name="honoursCancellation">Whether the check's token ends the wait.</param>
internal sealed class UnitTestHeldAuthenticationPolicy(bool honoursCancellation = true) : IAuthenticationPolicy
{
    private readonly TaskCompletionSource<PasswordLoginVerdict> verdict = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once a login check has started to wait.</summary>
    public Task Asked => asked.Task;

    /// <summary>Ends the wait with <paramref name="answer"/>.</summary>
    public void Answer(PasswordLoginVerdict answer) => verdict.TrySetResult(answer);

    /// <summary>Ends the wait with an <see cref="OperationCanceledException"/> no token asked for.</summary>
    public void GiveUp() => verdict.TrySetCanceled();

    public async ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken)
    {
        var answer = verdict.Task.WaitAsync(honoursCancellation ? cancellationToken : CancellationToken.None);
        asked.TrySetResult();
        return await answer;
    }

    public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) =>
        throw new NotSupportedException("The MQTT 5 broker never starts an HTTP authentication session.");
}
