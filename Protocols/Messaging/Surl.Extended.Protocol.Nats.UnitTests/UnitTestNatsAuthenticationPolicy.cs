using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Nats.UnitTests;

/// <summary>
/// Accepts <c>alice</c> with <c>secret</c> and the token <c>s3cret</c> (the empty-name account's
/// password); refuses no credentials as anonymous and anything else as wrong credentials, unless
/// <see cref="Verdict"/> says what to answer every login. No login is answered before
/// <see cref="LoginsHeldUntil"/> completes.
/// </summary>
internal sealed class UnitTestNatsAuthenticationPolicy : IAuthenticationPolicy
{
    private readonly TaskCompletionSource loginAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<PasswordLogin> Logins { get; } = [];

    public PasswordLoginVerdict? Verdict { get; init; }

    public Task LoginsHeldUntil { get; init; } = Task.CompletedTask;

    /// <summary>Completes when the server first asks for a login.</summary>
    public Task LoginAsked => loginAsked.Task;

    public async ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken)
    {
        Logins.Add(login);
        loginAsked.TrySetResult();
        await LoginsHeldUntil.WaitAsync(cancellationToken);
        return Verdict ?? Judge(login);
    }

    public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => throw new NotSupportedException();

    public static string PasswordOf(PasswordLogin login) =>
        login.Password is { } password ? Encoding.UTF8.GetString(password.Span) : "(none)";

    private static PasswordLoginVerdict Judge(PasswordLogin login) => (login.UserName, PasswordOf(login)) switch
    {
        (null, _) => PasswordLoginVerdict.RefusedAnonymous,
        ("", "s3cret" or "tok") when login.IsToken => PasswordLoginVerdict.Accepted,
        ("alice", "secret") => PasswordLoginVerdict.Accepted,
        _ => PasswordLoginVerdict.RefusedCredentials,
    };
}
