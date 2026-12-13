using Surl.Authentication;
using Surl.Kerberos;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// What the servers judge logins by, the keytab entries skipped, and what the SSH server proves
/// itself with: the start's authentication, composed before the data-directory lock is taken.
/// </summary>
/// <param name="Policy">The authentication policy.</param>
/// <param name="AccountNames">Every configured account's user name, the mail store's owners.</param>
/// <param name="AccountGroups">Every <c>--group</c>, expanded to account names (ADR-0102 decision 4.1).</param>
/// <param name="SkippedKeytabEntries">The <c>--keytab</c> entries of an enctype surl does not accept.</param>
/// <param name="SshHostKeys">The SSH host keys.</param>
/// <param name="Mailboxes">The mail domains and mailboxes (ADR-0102 decisions 1.1 and 1.2).</param>
/// <param name="SchemePolicies">The policy each server is composed with, by its scheme (ADR-0102 decision 4.3).</param>
internal sealed record ComposedAuthentication(
    AuthenticationPolicy Policy,
    IReadOnlyList<string> AccountNames,
    AccountGroupExpansion AccountGroups,
    IReadOnlyList<KerberosKeytabSkippedEntry> SkippedKeytabEntries,
    SshHostKeyComposition SshHostKeys,
    MailboxComposition Mailboxes,
    SchemeAuthenticationPolicies SchemePolicies)
{
    /// <summary>The policy the HTTP proxy judges logins by (ADR-0088 decision 5); one asking for no login unless set.</summary>
    public IAuthenticationPolicy ProxyPolicy { get; init; } = new AnonymousAuthenticationPolicy();

    /// <summary>Where the LDAP account source's per-login notes go once the log exists (ADR-0149 decision 9).</summary>
    public DirectoryNoteSink DirectoryNotes { get; init; } = new();

    /// <summary>The control endpoint's bearer token (ADR-0124 decision 7); <see langword="null"/> without <c>--control</c>.</summary>
    public Surl.Control.ControlToken? ControlToken { get; init; }

    /// <summary>The key <c>--oauth2-signing-key</c> names, read before the lock (ADR-0211 decision 4); <see langword="null"/> without it.</summary>
    public Surl.OpenIdProvider.OAuth2SigningKey? OAuth2SigningKey { get; init; }

    /// <summary>The private key <c>--odoh-key</c> names, read before the lock (ADR-0222 decision 2); <see langword="null"/> without it.</summary>
    public byte[]? ObliviousDohPrivateKey { get; init; }

    /// <summary>The keys <c>--privacy-pass-key</c> and <c>--privacy-pass-token-key</c> name, read before the lock (ADR-0224 decision 3); <see langword="null"/> without either.</summary>
    public PrivacyPassStartKeys? PrivacyPassKeys { get; init; }

    /// <summary>The private key <c>--ohttp-key</c> names, read before the lock (ADR-0215 decision 2); <see langword="null"/> without it.</summary>
    public byte[]? ObliviousHttpPrivateKey { get; init; }

    /// <summary>The keys <c>--wireguard-private-key</c> and <c>--wireguard-preshared-key</c> name, read before the lock (ADR-0219 decision 3); <see langword="null"/> without a <c>wireguard</c> option.</summary>
    internal WireGuardStartKeys? WireGuardKeys { get; init; }
}
