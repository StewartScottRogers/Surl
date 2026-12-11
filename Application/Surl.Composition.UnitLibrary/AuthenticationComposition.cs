using Surl.Authentication;
using Surl.Cli;
using Surl.Kerberos;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// The authentication policies, as the command line asks for them (ADR-0032, ADR-0051 section 6), and
/// start-up warning lines for loosening options (<see cref="WriteLooseningWarnings"/>). The origin policy
/// holds the accounts from every <c>--user</c>, then the <c>--user-file</c>, then the mailboxes, the
/// <c>--user-ldap</c> directory, the public keys of every <c>--authorized-keys</c> file, the <c>--keytab</c>
/// acceptor, the methods <c>--auth</c> accepts, and <c>--allow-anonymous</c> and <c>--allow-plaintext-auth</c>.
/// Every original and extended protocol server that judges a login or access
/// (<see cref="ProtocolServerRegistrations.Original"/>, <see cref="ExtendedProtocolServers.Registrations"/>)
/// is given it, as its scheme's view of the accounts (ADR-0102 decision 4.3), except the HTTP proxy and
/// the SOCKS server, which are given the separate proxy policy (ADR-0088 decision 5).
/// </summary>
public static class AuthenticationComposition
{
    private const string WarningPrefix = "surl: warning: ";

    // The method each --auth word names (ADR-0032 section 3, as ADR-0049 section 3 grows it).
    // gssapi without --keytab is refused before the policy is composed (ADR-0057, decision 1).
    private static readonly Dictionary<string, AuthenticationMethod> MethodsByWord = new(StringComparer.Ordinal)
    {
        ["negotiate"] = AuthenticationMethod.Negotiate,
        ["gssapi"] = AuthenticationMethod.Gssapi,
        ["ntlm"] = AuthenticationMethod.Ntlm,
        ["ntlmv1"] = AuthenticationMethod.NtlmV1,
        ["digest"] = AuthenticationMethod.Digest,
        ["scram-sha-256"] = AuthenticationMethod.ScramSha256,
        ["scram-sha-512"] = AuthenticationMethod.ScramSha512,
        ["scram-sha-1"] = AuthenticationMethod.ScramSha1,
        ["digest-md5"] = AuthenticationMethod.DigestMd5,
        ["cram-md5"] = AuthenticationMethod.CramMd5,
        ["apop"] = AuthenticationMethod.Apop,
        ["basic"] = AuthenticationMethod.Basic,
        ["plain"] = AuthenticationMethod.Plain,
        ["login"] = AuthenticationMethod.Login,
        ["bearer"] = AuthenticationMethod.Bearer,
        ["oauthbearer"] = AuthenticationMethod.OAuthBearer,
        ["xoauth2"] = AuthenticationMethod.XOAuth2,
        ["external"] = AuthenticationMethod.External,
        ["aws-sigv4"] = AuthenticationMethod.AwsSigV4,
    };

    /// <summary>
    /// Builds the policy: reads the <c>--user-file</c>, then each <c>--authorized-keys</c> file, then
    /// the <c>--keytab</c> file through <paramref name="readFile"/> when given, and composes the
    /// Negotiate, NTLM, Basic, Bearer, Digest and AWS Signature Version 4 methods over the accounts;
    /// the SSH server checks its logins against the accounts and the authorized keys (ADR-0051,
    /// section 6). The keytab's Kerberos acceptor rides on the settings, where SASL GSSAPI reads it
    /// (ADR-0057, decision 6).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="readFile">Reads a file's bytes, given its path as given.</param>
    /// <param name="timeProvider">The clock the refusal delay, the Digest nonces, the Signature Version 4 window and the Kerberos acceptor run on.</param>
    /// <param name="events">The instance's event stream, which the policy publishes each judged login on (ADR-0124, decision 1); none when <see langword="null"/>.</param>
    /// <param name="faults">The instance's fault plan, whose refuse-login rules the policy applies (ADR-0124, decision 4); none when <see langword="null"/>.</param>
    /// <param name="mailboxAccounts">The <c>--mailbox</c> and <c>--mailbox-file</c> accounts
    /// (<see cref="MailboxComposition.Accounts"/>), added after the <c>--user-file</c> ones (ADR-0102,
    /// decision 1.2); none when <see langword="null"/>.</param>
    /// <param name="ldapConnector">The seam <c>--user-ldap</c>'s directory is reached through; the TLS client connector when <see langword="null"/> (ADR-0149 decision 11).</param>
    /// <param name="ldapNote">Receives each login the directory refused, with its reason; none when <see langword="null"/>.</param>
    /// <returns>
    /// The policy, every account's user name, the <c>--user</c> ones first, which the mail
    /// store's owners are (ADR-0050, decision 2), and the keytab entries skipped for their enctype;
    /// or, when it cannot be built, <see langword="null"/> with the exit code and the message after
    /// the <c>surl: </c> prefix (ADR-0032, sections 1 and 2; ADR-0051, section 6; ADR-0057, decision 1;
    /// a mailbox named like a <c>--user-file</c> account, ADR-0101 decision 5).
    /// </returns>
    public static (AuthenticationPolicy? Policy, IReadOnlyList<string> AccountNames, IReadOnlyList<KerberosKeytabSkippedEntry> SkippedKeytabEntries, SurlExitCode ExitCode, string? FailureMessage) Compose(
        SurlCommandLine commandLine,
        Func<string, byte[]> readFile,
        TimeProvider timeProvider,
        ISurlEventPublisher? events = null,
        IFaultPlan? faults = null,
        IReadOnlyList<Account>? mailboxAccounts = null,
        ILdapDirectoryConnector? ldapConnector = null,
        Action<string>? ldapNote = null)
    {
        var (accounts, exitCode, failureMessage) = ReadAccounts(commandLine, readFile, mailboxAccounts ?? []);
        if (accounts is null)
        {
            return (null, [], [], exitCode, failureMessage);
        }

        var (authorizedKeys, keysExitCode, keysFailureMessage) = ReadAuthorizedKeys(commandLine, readFile);
        if (authorizedKeys is null)
        {
            return (null, [], [], keysExitCode, keysFailureMessage);
        }

        var (kerberosAcceptor, skippedKeytabEntries, keytabExitCode, keytabFailureMessage) = KeytabComposition.Read(commandLine, readFile, timeProvider);
        if (keytabFailureMessage is not null)
        {
            return (null, [], [], keytabExitCode, keytabFailureMessage);
        }

        var (directory, directoryExitCode, directoryFailureMessage) =
            LdapAccountSourceComposition.Compose(commandLine, readFile, timeProvider, ldapConnector, ldapNote);
        return directoryFailureMessage is not null
            ? (null, [], [], directoryExitCode, directoryFailureMessage)
            : (ComposePolicy(ComposeSettings(commandLine, accounts, events) with { AuthorizedKeys = authorizedKeys, KerberosAcceptor = kerberosAcceptor, LdapAccountSource = directory }, timeProvider, events, faults),
                [.. accounts.Select(account => account.UserName)],
                skippedKeytabEntries,
                SurlExitCode.Ok,
                null);
    }

    /// <summary>
    /// Builds the policy the HTTP proxy judges <c>Proxy-Authorization</c> by (ADR-0088 decision 5): over
    /// the <c>-U</c> accounts and then the <c>--proxy-user-file</c> alone, never the origin's accounts,
    /// with the <c>--proxy-auth</c> methods (Digest and Basic by default) and the loosening switches <c>--allow-anonymous</c> and
    /// <c>--allow-plaintext-auth</c>. That policy sets
    /// <see cref="AuthenticationSettings.RequiresLoginWithoutAccounts"/>, so without <c>--allow-anonymous</c> a request
    /// without credentials is challenged even when no proxy account is left: after the last one is removed, or from an
    /// empty <c>--proxy-user-file</c> (ADR-0132 amendment 4). With neither <c>-U</c> nor <c>--proxy-user-file</c> it is
    /// a <see cref="NoAccountProxyAuthenticationPolicy"/>, which asks for no login but still publishes a
    /// SOCKS5 GSS-API login and applies <c>refuse-login</c> to it.
    /// </summary>
    internal static (IAuthenticationPolicy? Policy, SurlExitCode ExitCode, string? FailureMessage) ComposeProxyPolicy(
        SurlCommandLine commandLine,
        Func<string, byte[]> readFile,
        TimeProvider timeProvider,
        ISurlEventPublisher? events,
        IFaultPlan? faults,
        RefusalDelayStop refusalDelayStop)
    {
        if (commandLine.ProxyAccounts.Count == 0 && commandLine.ProxyUserFile is null)
        {
            // With no proxy account every ticket the keytab's keys accept stands, so no account is matched.
            var anyPrincipal = ComposeSettings(new SurlCommandLine { AllowAnonymous = true }, []) with { RefusalDelayStop = refusalDelayStop };
            var kerberosLogins = ComposePolicy(anyPrincipal, timeProvider, events, faults);
            return (new NoAccountProxyAuthenticationPolicy(kerberosLogins), SurlExitCode.Ok, null);
        }

        var proxyView = commandLine with
        {
            Accounts = commandLine.ProxyAccounts,
            UserFile = commandLine.ProxyUserFile,
            GivenAuthenticationMethods = commandLine.AcceptedProxyAuthenticationMethods,
        };
        var (accounts, exitCode, failureMessage) = ReadUserAccounts(proxyView, readFile);
        if (accounts is null)
        {
            return (null, exitCode, failureMessage);
        }

        var settings = ComposeSettings(proxyView, accounts) with { RequiresLoginWithoutAccounts = true, RefusalDelayStop = refusalDelayStop };
        return (ComposePolicy(settings, timeProvider, events, faults), SurlExitCode.Ok, null);
    }

    /// <summary>
    /// Builds the policy <see cref="Compose"/> builds for a command line with no accounts and no
    /// loosening option, reading no file and with no event stream and no fault plan. To compose
    /// servers only to list their schemes, <see cref="SurlServerComposition"/> uses
    /// <see cref="SurlServerComposition.ComposePolicyWithoutAccounts"/> instead.
    /// </summary>
    /// <param name="timeProvider">The clock the refusal delay, the Digest nonces and the Signature Version 4 window run on.</param>
    /// <returns>The policy.</returns>
    public static AuthenticationPolicy ComposeWithoutAccounts(TimeProvider timeProvider) =>
        ComposePolicy(ComposeSettings(new SurlCommandLine(), []), timeProvider, null, null);

    /// <summary>
    /// Builds the settings the policy judges by: an account book of <paramref name="accounts"/>,
    /// the two loosening switches, and the methods <c>--auth</c> accepts (its default set without it).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="accounts">Every account, the <c>--user</c> ones first.</param>
    /// <returns>The settings.</returns>
    public static AuthenticationSettings ComposeSettings(SurlCommandLine commandLine, IReadOnlyList<Account> accounts) =>
        ComposeSettings(commandLine, accounts, null);

    /// <summary>
    /// Builds the settings as <see cref="ComposeSettings(SurlCommandLine, IReadOnlyList{Account})"/>
    /// does, over an account book that publishes each change of its accounts - added, removed, reset,
    /// restored - on <paramref name="events"/> (ADR-0124, decisions 1 and 3).
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="accounts">Every account, the <c>--user</c> ones first.</param>
    /// <param name="events">The instance's event stream; none when <see langword="null"/>.</param>
    /// <returns>The settings.</returns>
    public static AuthenticationSettings ComposeSettings(
        SurlCommandLine commandLine, IReadOnlyList<Account> accounts, ISurlEventPublisher? events) =>
        new(
            events is null ? new AccountBook(accounts) : new AccountBook(accounts, events),
            commandLine.AllowAnonymous,
            commandLine.AllowPlaintextAuthentication,
            commandLine.GivenAuthenticationMethods is { } words
                ? words.Select(word => MethodsByWord[word]).ToHashSet()
                : AuthenticationMethods.DefaultAccepted);

    /// <summary>
    /// Writes ADR-0032 section 9's warning line for each loosening option given, in its order,
    /// from the info level up (ADR-0033, section 7); the <c>--self-signed</c> line is not one of
    /// them, since it is written only when the throwaway certificate is made.
    /// </summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <param name="log">The log stream.</param>
    public static void WriteLooseningWarnings(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.LogLevel < LogLevel.Info)
        {
            return;
        }

        if (commandLine.AllowAnonymous)
        {
            log.WriteLine(WarningPrefix + "--allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)");
        }

        if (commandLine.AllowPlaintextAuthentication)
        {
            log.WriteLine(WarningPrefix + "--allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections");
        }

        LdapAccountSourceComposition.WriteWarning(commandLine, log);

        if (commandLine.GivenAuthenticationMethods is { } words)
        {
            log.WriteLine(WarningPrefix + $"--auth: accepted methods are {string.Join(", ", words)}");
        }

        if (commandLine.GivenProxyAuthenticationMethods is { } proxyWords)
        {
            log.WriteLine(WarningPrefix + $"--proxy-auth: accepted proxy methods are {string.Join(", ", proxyWords)}");
        }

        if (commandLine.S3Plaintext)
        {
            log.WriteLine(WarningPrefix + "--s3-plaintext: s3 is served as plain HTTP, without TLS");
        }

        if (commandLine.OciPlaintext)
        {
            log.WriteLine(WarningPrefix + "--oci-plaintext: oci is served as plain HTTP, without TLS");
        }

        if (commandLine.AzPlaintext)
        {
            log.WriteLine(WarningPrefix + "--az-plaintext: az is served as plain HTTP, without TLS");
        }

        if (commandLine.GsPlaintext)
        {
            log.WriteLine(WarningPrefix + "--gs-plaintext: gs is served as plain HTTP, without TLS");
        }
    }

    // The --user accounts, then the --user-file's (ADR-0032, section 2): a file that cannot be
    // read is 37, a malformed one 2, each naming the file as given and never a password.
    private static (IReadOnlyList<Account>? Accounts, SurlExitCode ExitCode, string? FailureMessage) ReadAccounts(
        SurlCommandLine commandLine, Func<string, byte[]> readUserFile, IReadOnlyList<Account> mailboxAccounts)
    {
        var (accounts, exitCode, failureMessage) = ReadUserAccounts(commandLine, readUserFile);
        if (accounts is null)
        {
            return (null, exitCode, failureMessage);
        }

        // A mailbox named like a --user-file account (ADR-0101 decision 5's conflicts; a --user one
        // is refused as the command line is read).
        var names = accounts.Select(account => account.UserName).ToHashSet(StringComparer.Ordinal);
        var taken = mailboxAccounts.FirstOrDefault(account => names.Contains(account.UserName));
        return taken is null
            ? ([.. accounts, .. mailboxAccounts], SurlExitCode.Ok, null)
            : (null, SurlExitCode.FailedInit, $"(2) option --mailbox: mailbox {taken.UserName} is also a --user-file account");
    }

    private static (IReadOnlyList<Account>? Accounts, SurlExitCode ExitCode, string? FailureMessage) ReadUserAccounts(
        SurlCommandLine commandLine, Func<string, byte[]> readUserFile)
    {
        IReadOnlyList<Account> userOptionAccounts =
            [.. commandLine.Accounts.Select(account => new Account(account.UserName, account.Password))];
        if (commandLine.UserFile is not { } userFile)
        {
            return (userOptionAccounts, SurlExitCode.Ok, null);
        }

        byte[] content;
        try
        {
            content = readUserFile(userFile);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (null, SurlExitCode.CouldNotReadFile, $"(37) Could not read user file {userFile}");
        }

        var parsed = UserFileParser.Parse(content, userOptionAccounts);
        return parsed.Failure is { } lineFailure
            ? (null, SurlExitCode.FailedInit, $"(2) User file {userFile}, {lineFailure.Describe()}")
            : (parsed.Accounts, SurlExitCode.Ok, null);
    }

    // Every --authorized-keys file, in command-line order (ADR-0051, section 6): a file that
    // cannot be read is 37, a malformed line 2, each naming the file as given and never a key.
    private static (AuthorizedKeyBook? AuthorizedKeys, SurlExitCode ExitCode, string? FailureMessage) ReadAuthorizedKeys(
        SurlCommandLine commandLine, Func<string, byte[]> readFile)
    {
        List<AuthorizedKey> keys = [];
        foreach (var (userName, file) in commandLine.AuthorizedKeys)
        {
            byte[] content;
            try
            {
                content = readFile(file);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                return (null, SurlExitCode.CouldNotReadFile, $"(37) Could not read authorized keys {file}");
            }

            var parsed = AuthorizedKeysParser.Parse(content, userName);
            if (parsed.Failure is { } lineFailure)
            {
                return (null, SurlExitCode.FailedInit, $"(2) Authorized keys {file}, {lineFailure.Describe()}");
            }

            keys.AddRange(parsed.Keys);
        }

        return (new AuthorizedKeyBook(keys), SurlExitCode.Ok, null);
    }

    internal static AuthenticationPolicy ComposePolicy(
        AuthenticationSettings settings, TimeProvider timeProvider, ISurlEventPublisher? events, IFaultPlan? faults) =>
        new(
            settings,
            [
                new NegotiateAuthenticationMethod(settings.Accounts, settings.KerberosAcceptor, settings.AllowAnonymous),
                new NtlmAuthenticationMethod(settings.Accounts),
                new BasicAuthenticationMethod(settings.Accounts),
                new BearerAuthenticationMethod(settings.Accounts),
                new DigestAuthenticationMethod(settings.Accounts, timeProvider),
                new AwsSigV4AuthenticationMethod(settings.Accounts, timeProvider),
            ],
            timeProvider,
            events,
            faults);
}
