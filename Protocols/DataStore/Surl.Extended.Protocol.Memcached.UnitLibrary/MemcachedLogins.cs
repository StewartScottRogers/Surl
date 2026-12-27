using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>Judges one connection's logins through the two policies (ADR-0234 decision 5). Nothing here logs a secret.</summary>
internal sealed class MemcachedLogins(
    IAuthenticationPolicy authenticationPolicy,
    IAuthenticationPolicy optionalLoginPolicy,
    ExchangeContext context,
    IConnection connection,
    bool allowsPlaintextAuth)
{
    /// <summary>Judges the login a connection must make; the policy waits its delay on a refusal.</summary>
    public async ValueTask<bool> TryLogInAsync(MemcachedCredentials credentials)
    {
        var verdict = await JudgeAsync(authenticationPolicy, credentials);

        if (verdict is PasswordLoginVerdict.Accepted or PasswordLoginVerdict.AcceptedUnchecked)
        {
            return true;
        }

        context.Log.Note($"A login was refused ({verdict}); answered {MemcachedReplyLines.AuthenticationFailure}.");
        return false;
    }

    /// <summary>
    /// The reply to a <c>set</c> of the key <c>auth</c> where no login is needed, when its data is a
    /// right login, so nothing is stored; otherwise <see langword="null"/>, and the set is an ordinary one.
    /// </summary>
    public async ValueTask<string?> ReplyToOptionalLoginAsync(ReadOnlyMemory<byte> data)
    {
        if (MemcachedCredentials.Read(data.Span) is not { } credentials
            || await JudgeAsync(optionalLoginPolicy, credentials) != PasswordLoginVerdict.Accepted)
        {
            return null;
        }

        return connection.TlsSession is not null || allowsPlaintextAuth
            ? MemcachedReplyLines.Stored
            : MemcachedReplyLines.AuthenticationFailure;
    }

    private ValueTask<PasswordLoginVerdict> JudgeAsync(IAuthenticationPolicy policy, MemcachedCredentials credentials) =>
        policy.CheckPasswordLoginAsync(
            new PasswordLogin(context.Scheme, credentials.UserName, credentials.Password, connection.TlsSession, LoginExchange.Of(context)),
            context.CancellationToken);
}
