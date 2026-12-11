using Surl.Authentication;

namespace Surl.Composition.Stores;

/// <summary>Builds the anonymous-allowing authentication policy a test-built broker or server asks, with no accounts.</summary>
internal static class TestAuthenticationPolicy
{
    /// <summary>Builds a policy that lets any client in and holds no accounts.</summary>
    /// <returns>The policy.</returns>
    public static AuthenticationPolicy AllowingAnonymous() =>
        new(
            new AuthenticationSettings(new AccountBook([]), AllowAnonymous: true, AllowPlaintextAuthentication: false, AuthenticationMethods.DefaultAccepted),
            [],
            TimeProvider.System);
}
