using System.Text;
using Surl.Authentication;
using Surl.Cli;
using Surl.OpenIdProvider;

namespace Surl.Composition;

/// <summary>
/// The OpenID Connect provider's users (ADR-0211 decision 4): an account of the account book is a user only when an
/// <c>--oauth2-user</c> names it, and logs in with the password the account has for every other protocol, so the same
/// account answers over SFTP, IMAP and HTTP Basic. The book is read at each login, so a password changed or an account
/// removed while the server runs is judged at once.
/// </summary>
/// <param name="accounts">The account book, in the view of the HTTP server.</param>
/// <param name="users">Every <c>--oauth2-user</c>.</param>
internal sealed class AccountBookOAuth2UserDirectory(AccountBook accounts, IEnumerable<OAuth2UserDefinition> users) : IOAuth2UserDirectory
{
    private readonly Dictionary<string, OAuth2UserDefinition> users = users.ToDictionary(user => user.Account, StringComparer.Ordinal);

    /// <inheritdoc/>
    public OAuth2User? Authenticate(string account, string password) =>
        users.TryGetValue(account, out var user) && accounts.CheckPassword(account, Encoding.UTF8.GetBytes(password))
            ? new OAuth2User(user.Account, user.Claims)
            : null;
}
