using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Memcached;

/// <summary>
/// A hand-written policy for the server's tests with one account, <c>alice</c> with password
/// <c>s3cret</c>. A right password over plain text is refused unless told otherwise.
/// </summary>
internal sealed class UnitTestMemcachedAuthenticationPolicy(bool allowsPlaintext, bool hasAccounts = true) : IAuthenticationPolicy
{
    public List<PasswordLogin> Logins { get; } = [];

    public ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(PasswordLogin login, CancellationToken cancellationToken)
    {
        Logins.Add(login);
        return ValueTask.FromResult(Judge(login));
    }

    public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) => throw new NotSupportedException();

    private PasswordLoginVerdict Judge(PasswordLogin login)
    {
        var password = Encoding.UTF8.GetString(login.Password.GetValueOrDefault().Span);

        if (!hasAccounts || (login.UserName, password) is not ("alice", "s3cret"))
        {
            return PasswordLoginVerdict.RefusedCredentials;
        }

        return allowsPlaintext || login.TlsSession is not null
            ? PasswordLoginVerdict.Accepted
            : PasswordLoginVerdict.RefusedPlaintext;
    }
}
