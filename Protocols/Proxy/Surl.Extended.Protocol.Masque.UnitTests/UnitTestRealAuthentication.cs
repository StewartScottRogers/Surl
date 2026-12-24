using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Masque;

/// <summary>Surl's own authentication policy for one account, <c>alice</c> with the password <c>secret</c>, offering Basic.</summary>
internal static class UnitTestRealAuthentication
{
    /// <summary><c>proxy-authorization</c> for <c>alice:secret</c>.</summary>
    public const string RightPassword = "Basic YWxpY2U6c2VjcmV0";

    /// <summary><c>proxy-authorization</c> for <c>alice:wrong</c>.</summary>
    public const string WrongPassword = "Basic YWxpY2U6d3Jvbmc=";

    /// <summary>Builds the policy.</summary>
    /// <param name="events">Where each judged login is published.</param>
    /// <returns>The policy.</returns>
    public static AuthenticationPolicy ForAlice(ISurlEventPublisher events)
    {
        var accounts = new AccountBook([new Account("alice", "secret")]);
        return new AuthenticationPolicy(
            new AuthenticationSettings(accounts, AllowAnonymous: false, AllowPlaintextAuthentication: true, AuthenticationMethods.DefaultAccepted),
            [new BasicAuthenticationMethod(accounts)],
            TimeProvider.System,
            events);
    }
}
