using System.Security.Cryptography;
using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Authentication;

/// <summary>
/// Judges logins by its <see cref="Settings"/> (ADR-0032, sections 4, 5 and 8), answering a login
/// refused after its credential was checked only after <see cref="RefusalDelay"/> on the injected
/// <see cref="TimeProvider"/>. <c>Surl.Composition</c> builds it for the servers, per scheme over
/// that scheme's view of the accounts, and for a proxy given <c>-U</c> or
/// <c>--proxy-user-file</c>; a proxy given neither has <c>Surl.Composition</c>'s
/// <c>NoAccountProxyAuthenticationPolicy</c>, which asks for no login and has an instance of this
/// class, with no accounts and <c>AllowAnonymous</c>, judge only its Kerberos logins. Except for
/// a storage service's credentials (ADR-0108, ADR-0109, ADR-0110), a plain-text secret on an
/// unencrypted connection is refused unchecked unless <c>--allow-plaintext-auth</c> or
/// <c>--allow-anonymous</c>. HTTP credentials other than a storage service's, SASL mechanisms,
/// <c>APOP</c> and SMB's NTLMv1 are offered and checked only when their
/// <see cref="AuthenticationMethod"/> is accepted.
/// <see cref="AuthenticationSettings.AcceptedMethods"/> does not decide
/// <see cref="CheckPasswordLoginAsync"/>'s password and token logins, SSH logins, a storage
/// service's credentials or the logins <see cref="JudgeKerberosLoginAsync"/> judges, so neither
/// <c>--auth</c> nor <c>--proxy-auth</c> changes how a SOCKS5 GSS-API login is judged (ADR-0165,
/// amendment 1). Unless <see cref="AuthenticationSettings.AllowAnonymous"/> is set - by
/// <c>--allow-anonymous</c>, or on the instance that judges the Kerberos logins of a proxy given
/// no proxy account - a login with no local account is accepted in two cases only, even when there
/// are no accounts at all: a password login for a name the account book does not hold, which the
/// <see cref="AuthenticationSettings.LdapAccountSource"/> accepts (ADR-0149, decision 6), and an
/// SSH public-key login with a verified signature by a key
/// <see cref="AuthenticationSettings.AuthorizedKeys"/> holds for the user (ADR-0051, section 6).
/// A token issued to an account is honoured while the account book names it, and a directory user's
/// for a bounded time after a login the directory accepted here (<see cref="HonoursTokenIssuedTo"/>).
/// As the <see cref="IMailAuthenticationPolicy"/>, an <see cref="ISaslAuthenticationPolicy"/>, it
/// offers and runs the SASL mechanisms whose methods are accepted (ADR-0049, sections 2 and 5):
/// <c>GSSAPI</c>, offered on any connection when <c>--keytab</c> gave a Kerberos acceptor
/// (ADR-0057, decision 9); <c>SCRAM-SHA-256</c>, <c>SCRAM-SHA-512</c>, <c>SCRAM-SHA-1</c>,
/// <c>DIGEST-MD5</c>, <c>CRAM-MD5</c> and <c>NTLM</c>, offered on any connection;
/// <c>OAUTHBEARER</c>, <c>XOAUTH2</c>, <c>PLAIN</c> and <c>LOGIN</c>, all plain-text, so offered
/// only over TLS or with <c>--allow-plaintext-auth</c>, and run then or under
/// <c>--allow-anonymous</c>; <c>EXTERNAL</c>, offered and run only on a connection with a verified
/// TLS client certificate; and <c>GSS-SPNEGO</c>, accepted by <c>negotiate</c>, offered for
/// <c>ldap</c> and <c>ldaps</c> and run only where the server says a security layer can follow
/// (ADR-0072, decision 4). It also offers and checks POP3 <c>APOP</c> when <c>--auth</c> accepts it.
/// As the <see cref="ISshAuthenticationPolicy"/> it checks SSH passwords against the accounts and,
/// for a name they do not hold, the <see cref="AuthenticationSettings.LdapAccountSource"/>
/// (ADR-0149, decision 2), never refusing one as plain-text since SSH encrypts first, and public
/// keys against <see cref="AuthenticationSettings.AuthorizedKeys"/> (ADR-0051, sections 6 and 7);
/// under <c>--allow-anonymous</c> it accepts both unchecked. As the
/// <see cref="ISmbAuthenticationPolicy"/> it checks an SMB session setup's NTLMv1 NT response
/// against the accounts when <c>--auth</c> accepts <c>ntlmv1</c>, on <c>smb</c> and <c>smbs</c> alike
/// (ADR-0073, decision 3).
/// </summary>
public sealed class AuthenticationPolicy : IAuthenticationPolicy, IMailAuthenticationPolicy, ISshAuthenticationPolicy, ISmbAuthenticationPolicy
{
    private const string ApopMethod = "APOP";

    private const string SshPublicKeyMethod = "publickey";

    private const string GssapiMechanismName = "GSSAPI";

    private static readonly SshLoginVerdict SshRefusedUnchecked = new(SshLoginOutcome.Refused, null, null);

    private static readonly SshLoginVerdict SshAcceptedUnchecked = new(SshLoginOutcome.AcceptedUnchecked, null, null);

    private static readonly SshLoginVerdict SshKeyAcceptable = new(SshLoginOutcome.KeyAcceptable, null, null);

    private const string SmbNtlmV1Method = "ntlmv1";

    private static readonly SmbLoginVerdict SmbRefusedUnchecked = new(SmbLoginOutcome.Refused, null, null);

    private static readonly SmbLoginVerdict SmbAcceptedUnchecked = new(SmbLoginOutcome.AcceptedUnchecked, null, null);

    private static readonly SaslLoginStep RefusedApop =
        new(SaslLoginOutcome.RefusedMechanism, ReadOnlyMemory<byte>.Empty, null, null);

    private static readonly SaslLoginStep AcceptedApopUnchecked =
        new(SaslLoginOutcome.AcceptedUnchecked, ReadOnlyMemory<byte>.Empty, null, null);

    // The random part of a CRAM-MD5 challenge: 16 hex digits (ADR-0049, section 5).
    private const int TimestampNonceLength = 8;

    /// <summary>
    /// How long a refused credential waits before it is answered (ADR-0032, section 8).
    /// </summary>
    public static readonly TimeSpan RefusalDelay = TimeSpan.FromSeconds(1);

    private readonly AuthenticationSettings settings;
    private readonly IReadOnlyList<IHttpAuthenticationMethod> httpMethods;
    private readonly TimeProvider timeProvider;
    private readonly IReadOnlyList<SaslMechanism> saslMechanisms;
    private readonly ISurlEventPublisher events;
    private readonly IFaultPlan faults;
    private readonly AcceptedDirectoryLogins acceptedDirectoryLogins;

    /// <summary>
    /// The scheme a <see cref="LoginJudgedEvent"/> and a <see cref="FaultPoint"/> name for an HTTP
    /// login that carries no <see cref="LoginExchange"/> (its session was started without one):
    /// every scheme the HTTP family serves (<c>https</c>, <c>ws</c>, <c>rtsp</c> ...) is then named
    /// <c>http</c>. With one, they name its scheme.
    /// </summary>
    public const string HttpLoginScheme = "http";

    /// <summary>
    /// The scheme an SSH login (<c>scp</c>, <c>sftp</c>) is published and matched under when its
    /// request does not carry its listen URL's scheme. An LDAP account source is asked about the
    /// <see cref="AuthenticationSettings.ForScheme"/> view's scheme instead, where there is one.
    /// </summary>
    public const string SshLoginScheme = "ssh";

    /// <summary>
    /// The scheme an SMB login (<c>smb</c>, <c>smbs</c>) is published and matched under when its
    /// request carries no <see cref="LoginExchange"/>; with one, the exchange's scheme is used.
    /// </summary>
    public const string SmbLoginScheme = "smb";

    /// <summary>
    /// The <see cref="LoginJudgedEvent.Mechanism"/> of a login judged by
    /// <see cref="CheckPasswordLoginAsync"/>.
    /// </summary>
    public const string PasswordMechanism = "password";

    /// <summary>
    /// Applies <paramref name="settings"/>, verifying HTTP credentials with those of
    /// <paramref name="httpMethods"/> that <see cref="AuthenticationSettings.AcceptedMethods"/> names,
    /// publishing each judged login on <paramref name="events"/> and refusing a login
    /// <paramref name="faults"/> finds a <see cref="FaultKind.RefuseLogin"/> rule for (ADR-0124,
    /// decisions 1 and 4).
    /// </summary>
    /// <param name="settings">The accounts and loosening options.</param>
    /// <param name="httpMethods">Every HTTP method this build implements; at most one per method.</param>
    /// <param name="timeProvider">
    /// The clock the refusal delay waits on, <c>CRAM-MD5</c> challenges carry, and the storage
    /// services' credential checks and the accepted directory logins read.
    /// </param>
    /// <param name="events">
    /// Where each judged login is published; <see langword="null"/> means
    /// <see cref="DiscardingSurlEventPublisher.Instance"/>.
    /// </param>
    /// <param name="faults">
    /// The fault plan asked before a login is accepted; <see langword="null"/> means
    /// <see cref="EmptyFaultPlan.Instance"/>.
    /// </param>
    /// <exception cref="ArgumentException">Two of <paramref name="httpMethods"/> verify the same method.</exception>
    public AuthenticationPolicy(
        AuthenticationSettings settings,
        IEnumerable<IHttpAuthenticationMethod> httpMethods,
        TimeProvider timeProvider,
        ISurlEventPublisher? events = null,
        IFaultPlan? faults = null)
        : this(settings, httpMethods, timeProvider, RandomSaslNonceSource.Instance, RandomNtlmServerChallengeSource.Instance, events, faults)
    {
    }

    /// <summary>
    /// As the public constructor, with the SASL challenges' random bytes from
    /// <paramref name="nonceSource"/> and SASL <c>NTLM</c>'s server challenges from
    /// <paramref name="ntlmServerChallenges"/>, so tests can check answers measured from upstream curl.
    /// </summary>
    /// <param name="settings">The accounts and loosening options.</param>
    /// <param name="httpMethods">Every HTTP method this build implements; at most one per method.</param>
    /// <param name="timeProvider">
    /// The clock the refusal delay waits on, <c>CRAM-MD5</c> challenges carry, and the storage
    /// services' credential checks and the accepted directory logins read.
    /// </param>
    /// <param name="nonceSource">
    /// Where the random bytes of <c>CRAM-MD5</c> and <c>DIGEST-MD5</c> challenges and of SCRAM server
    /// nonces come from.
    /// </param>
    /// <param name="ntlmServerChallenges">Where SASL <c>NTLM</c>'s server challenges come from.</param>
    /// <param name="events">Where each judged login is published; <see langword="null"/> publishes nothing.</param>
    /// <param name="faults">The fault plan asked before a login is accepted; <see langword="null"/> finds none.</param>
    internal AuthenticationPolicy(
        AuthenticationSettings settings,
        IEnumerable<IHttpAuthenticationMethod> httpMethods,
        TimeProvider timeProvider,
        ISaslNonceSource nonceSource,
        INtlmServerChallengeSource ntlmServerChallenges,
        ISurlEventPublisher? events = null,
        IFaultPlan? faults = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(httpMethods);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(settings.AcceptedMethods, nameof(settings));

        var implemented = httpMethods.ToList();
        if (implemented.DistinctBy(method => method.Method).Count() != implemented.Count)
        {
            throw new ArgumentException("An HTTP authentication method is given twice.", nameof(httpMethods));
        }

        this.settings = settings;
        this.httpMethods = [.. implemented
            .Select(method => AskingTheDirectory(method, settings))
            .Where(method => settings.AcceptedMethods.Contains(method.Method))
            .OrderBy(method => method.Method)];
        this.timeProvider = timeProvider;
        acceptedDirectoryLogins = new AcceptedDirectoryLogins(timeProvider);
        PasswordCheck = new AccountBookAndDirectoryPasswordCheck(settings.Accounts, settings.LdapAccountSource);
        ServiceSignatureVerifier = new AwsSigV4AuthenticationMethod(settings.Accounts, timeProvider);
        AzureStorageVerifier = new AzureStorageVerifier(settings.Accounts, timeProvider);
        GoogleV4HmacVerifier = new GoogleV4HmacAuthenticationMethod(settings.Accounts, timeProvider);
        NonceSource = nonceSource;
        NtlmServerChallenges = ntlmServerChallenges;
        this.events = events ?? DiscardingSurlEventPublisher.Instance;
        this.faults = faults ?? EmptyFaultPlan.Instance;
        saslMechanisms = [.. SaslMechanism.InOfferOrder.Where(mechanism => settings.AcceptedMethods.Contains(mechanism.Method))];
    }

    // The account a token login is noted under (ADR-0128, decision 2).
    private const string BearerTokenNote = "bearer token";

    /// <inheritdoc/>
    public async ValueTask<PasswordLoginVerdict> CheckPasswordLoginAsync(
        PasswordLogin login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(login);
        cancellationToken.ThrowIfCancellationRequested();

        var checkStartedAt = timeProvider.GetUtcNow();
        var verdict = JudgePasswordLogin(login);
        var isAcceptedByTheDirectory = verdict == PasswordLoginVerdict.RefusedCredentials
            && await IsAcceptedByTheDirectoryAsync(login, cancellationToken).ConfigureAwait(false);
        if (isAcceptedByTheDirectory)
        {
            verdict = PasswordLoginVerdict.Accepted;
        }

        if (verdict is PasswordLoginVerdict.Accepted or PasswordLoginVerdict.RefusedCredentials)
        {
            var acceptedAccountName = verdict == PasswordLoginVerdict.Accepted ? login.UserName : null;
            var userAsNoted = login.IsToken ? BearerTokenNote : login.UserName;
            verdict = await ConcludeCheckedLoginAsync(login.Scheme, PasswordMechanism, userAsNoted, acceptedAccountName, login.Exchange, cancellationToken)
                .ConfigureAwait(false)
                ? PasswordLoginVerdict.Accepted
                : PasswordLoginVerdict.RefusedCredentials;
        }

        if (verdict == PasswordLoginVerdict.RefusedCredentials)
        {
            // Counted from the check's start, so a slow directory does not stack its latency on the delay.
            await WaitRefusalDelayAsync(cancellationToken, checkStartedAt).ConfigureAwait(false);
        }
        else if (isAcceptedByTheDirectory)
        {
            // Accepted by the directory and refused by no fault, so the user's tokens are honoured from now.
            acceptedDirectoryLogins.Record(login.UserName!);
        }

        return verdict;
    }

    /// <summary>
    /// The <see cref="LoginJudgedEvent.Mechanism"/> of a Kerberos login judged by
    /// <see cref="JudgeKerberosLoginAsync"/>.
    /// </summary>
    public const string GssapiMechanism = "gssapi";

    /// <summary>
    /// A SOCKS5 GSS-API login (ADR-0165, decisions 7 to 9 and amendment 1). An accepted token is
    /// accepted only when an account of exactly the client principal's name (<c>user@EXAMPLE.COM</c>,
    /// compared ordinally; its password unused) exists at the moment of the login, so an empty account
    /// book refuses every principal; under <c>--allow-anonymous</c> no account is asked for. A refused
    /// token, and an accepted token naming no account, never ask the fault plan; any other login is
    /// refused when a <see cref="FaultKind.RefuseLogin"/> rule matches the principal. Every login
    /// publishes a <see cref="LoginJudgedEvent"/> naming the principal of an accepted token, and a
    /// refusal is answered after <see cref="RefusalDelay"/>.
    /// </summary>
    /// <param name="login">The server's verdict on the token, with the principal it named.</param>
    /// <param name="cancellationToken">Cancels the judgement and the refusal delay.</param>
    /// <returns>Whether the login is accepted.</returns>
    public async ValueTask<bool> JudgeKerberosLoginAsync(KerberosLogin login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(login);
        cancellationToken.ThrowIfCancellationRequested();

        var judgementStartedAt = timeProvider.GetUtcNow();
        var isAccepted = await ConcludeCheckedLoginAsync(
            login.Scheme, GssapiMechanism, login.IsTokenAccepted ? login.ClientPrincipal : null, FindKerberosAccountName(login), login.Exchange, cancellationToken)
            .ConfigureAwait(false);
        if (!isAccepted)
        {
            var remaining = RefusalDelay - (timeProvider.GetUtcNow() - judgementStartedAt);
            if (remaining > TimeSpan.Zero)
            {
                await DelayRefusalAsync(remaining, cancellationToken).ConfigureAwait(false);
            }
        }

        return isAccepted;
    }

    // The account an accepted token logs in as: the principal's name when an account has it, or any
    // principal under --allow-anonymous (ADR-0165, amendment 1).
    private string? FindKerberosAccountName(KerberosLogin login)
    {
        if (!login.IsTokenAccepted)
        {
            return null;
        }

        var principal = login.ClientPrincipal ?? string.Empty;

        return settings.AllowAnonymous || settings.Accounts.HasNamedAccount(principal) ? principal : null;
    }

    // Asks the directory about a login the account book cannot settle; false for every other login.
    private async ValueTask<bool> IsAcceptedByTheDirectoryAsync(PasswordLogin login, CancellationToken cancellationToken)
    {
        if (!IsForTheDirectory(login))
        {
            return false;
        }

        var result = await settings.LdapAccountSource!
            .CheckAsync(login.Scheme, login.UserName!, login.Password!.Value, cancellationToken).ConfigureAwait(false);

        return result.IsAccepted;
    }

    // A password login the account book cannot settle, for a name the book does not hold (ADR-0149, decision 6).
    private bool IsForTheDirectory(PasswordLogin login) =>
        settings.LdapAccountSource is not null
        && !string.IsNullOrEmpty(login.UserName)
        && login.Password is not null
        && !settings.Accounts.HoldsAccountNamed(login.UserName);

    /// <summary>
    /// Ends the judgement of a login whose credentials were checked (ADR-0124, decisions 1 and 4):
    /// an accepted login is refused when the fault plan finds a <see cref="FaultKind.RefuseLogin"/>
    /// rule for its scheme and account, which publishes a <see cref="FaultAppliedEvent"/>; either way
    /// a <see cref="LoginJudgedEvent"/> is published. The caller answers a refusal as it answers a
    /// wrong credential, after <see cref="RefusalDelay"/>.
    /// </summary>
    /// <param name="scheme">The scheme the login was made over.</param>
    /// <param name="mechanism">The login method or mechanism.</param>
    /// <param name="user">The user name as the client gave it, or <see langword="null"/> when none could be read.</param>
    /// <param name="acceptedAccountName">The account the credentials matched, or <see langword="null"/> when they did not.</param>
    /// <param name="exchange">The exchange the login was made in, or <see langword="null"/> when unknown.</param>
    /// <param name="cancellationToken">Cancels the fault plan's search.</param>
    /// <returns>Whether the login stays accepted.</returns>
    internal async ValueTask<bool> ConcludeCheckedLoginAsync(
        string scheme, string mechanism, string? user, string? acceptedAccountName, LoginExchange? exchange, CancellationToken cancellationToken)
    {
        var isRefusedByFault = acceptedAccountName is not null
            && await IsRefusedByFaultAsync(scheme, acceptedAccountName, exchange, cancellationToken).ConfigureAwait(false);
        var isAccepted = acceptedAccountName is not null && !isRefusedByFault;
        PublishJudgedLogin(scheme, user, mechanism, isAccepted, isRefusedByFault, exchange);

        return isAccepted;
    }

    /// <summary>
    /// Asks the fault plan whether an accepted login is to be refused, publishing the
    /// <see cref="FaultAppliedEvent"/> when it is. A rule of any kind but
    /// <see cref="FaultKind.RefuseLogin"/> is not applied at a login.
    /// </summary>
    /// <param name="scheme">The scheme the login was made over.</param>
    /// <param name="accountName">The account the credentials matched.</param>
    /// <param name="exchange">
    /// The exchange the login was made in, or <see langword="null"/> when unknown; its scheme wins over
    /// <paramref name="scheme"/>, and its ID and listen URL scope the rule.
    /// </param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>Whether the login is refused by a fault.</returns>
    internal async ValueTask<bool> IsRefusedByFaultAsync(
        string scheme, string accountName, LoginExchange? exchange, CancellationToken cancellationToken)
    {
        var point = new FaultPoint(FaultStage.Login)
        {
            Scheme = exchange?.Scheme ?? scheme,
            Account = accountName,
            ExchangeId = exchange?.ExchangeId,
            ListenUrl = exchange?.ReportedListenUrl,
        };
        if (await faults.FindAsync(point, cancellationToken).ConfigureAwait(false) is not { Kind: FaultKind.RefuseLogin } rule)
        {
            return false;
        }

        events.Publish(new FaultAppliedEvent(rule.Id, rule.Kind, FaultStage.Login, exchange?.ExchangeId, accountName));
        return true;
    }

    /// <summary>
    /// Publishes a <see cref="LoginJudgedEvent"/>, which never carries a secret.
    /// </summary>
    /// <param name="scheme">The scheme the login was made over.</param>
    /// <param name="user">The user name as the client gave it; <see langword="null"/> is published empty.</param>
    /// <param name="mechanism">The login method or mechanism.</param>
    /// <param name="isAccepted">Whether the login was accepted.</param>
    /// <param name="isRefusedByFault">Whether a fault refused it.</param>
    /// <param name="exchange">The exchange the login was made in, or <see langword="null"/> when unknown; its scheme wins.</param>
    internal void PublishJudgedLogin(
        string scheme, string? user, string mechanism, bool isAccepted, bool isRefusedByFault, LoginExchange? exchange) =>
        events.Publish(new LoginJudgedEvent(
            exchange?.ExchangeId, exchange?.Scheme ?? scheme, user ?? string.Empty, mechanism, isAccepted, isRefusedByFault));

    /// <inheritdoc/>
    public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession) =>
        new HttpAuthenticationSession(this, tlsSession is not null);

    /// <inheritdoc/>
    public IHttpAuthenticationSession StartHttpConnection(TlsSession? tlsSession, LoginExchange? exchange) =>
        new HttpAuthenticationSession(this, tlsSession is not null, exchange);

    /// <summary>
    /// Whether the account book, as this policy's <see cref="AuthenticationSettings.Accounts"/> view
    /// shows it, holds a named account of exactly <paramref name="name"/> now. A directory user, a name
    /// only the <see cref="AuthenticationSettings.LdapAccountSource"/> knows, is never named, logged in
    /// or not (ADR-0167, Amendment 3, point 5). The empty name never matches.
    /// </summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns><see langword="true"/> only when a named account has that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool NamesAccount(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return settings.Accounts.HasNamedAccount(name);
    }

    /// <summary>
    /// Whether a token issued to <paramref name="accountName"/> is still honoured (ADR-0167,
    /// decision 4 and Amendment 3): when <see cref="NamesAccount"/> names it, or when both this
    /// policy's <see cref="CheckPasswordLoginAsync"/> accepted the name through the directory, no
    /// fault refusing it, less than one hour ago on the injected <see cref="TimeProvider"/>, and the
    /// account book has never held an account of that name, on any scheme, since it was built. A
    /// refused login neither ends nor renews that hour. At most 10000 such names are kept; when full,
    /// those an hour old or older are dropped, then the one whose last login is oldest. It contacts no
    /// directory, publishes no event and asks no fault rule.
    /// </summary>
    /// <param name="accountName">The name the token was issued to, compared ordinally.</param>
    /// <returns><see langword="true"/> when the token is still honoured.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="accountName"/> is <see langword="null"/>.</exception>
    public bool HonoursTokenIssuedTo(string accountName)
    {
        ArgumentNullException.ThrowIfNull(accountName);

        return NamesAccount(accountName)
            || (acceptedDirectoryLogins.IsRecentlyAccepted(accountName) && !settings.Accounts.HasEverHeldAccountNamed(accountName));
    }

    /// <summary>
    /// The accepted SASL mechanisms that may be used on a connection in this TLS state, in
    /// ADR-0049 section 2's order; the clear-password login when a plain-text secret may be sent;
    /// <c>APOP</c> whenever <c>--auth</c> accepts it, since it sends no plain-text secret. It does
    /// not depend on whether any account is configured.
    /// </summary>
    /// <param name="tlsSession">The connection's TLS session; <see langword="null"/> means unencrypted.</param>
    /// <returns>What the mail server advertises.</returns>
    public MailLoginOffer GetMailLoginOffer(TlsSession? tlsSession)
    {
        var isEncrypted = tlsSession is not null;

        return new MailLoginOffer(
            OfferedSaslMechanismNames(tlsSession),
            OffersPlaintextSecrets(isEncrypted),
            settings.AcceptedMethods.Contains(AuthenticationMethod.Apop));
    }

    /// <summary>
    /// The SASL mechanisms <see cref="GetMailLoginOffer"/> offers on a connection in this TLS
    /// state, the same for every scheme, except that <c>ldap</c> and <c>ldaps</c> also offer
    /// <c>GSS-SPNEGO</c> right after <c>GSSAPI</c> when <c>--auth</c> accepts <c>negotiate</c>
    /// (ADR-0072, decision 4).
    /// </summary>
    /// <param name="request">The connection's scheme and TLS state.</param>
    /// <returns>The mechanisms' registered names, upper case, in offer order.</returns>
    public IReadOnlyList<string> GetSaslMechanisms(SaslOfferRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var names = OfferedSaslMechanismNames(request.TlsSession);
        if (!IsLdapScheme(request.Scheme) || !settings.AcceptedMethods.Contains(AuthenticationMethod.Negotiate))
        {
            return names;
        }

        var afterGssapi = names.Count > 0 && names[0] == GssapiMechanismName ? 1 : 0;
        return [.. names.Take(afterGssapi), SaslMechanism.GssSpnego.Name, .. names.Skip(afterGssapi)];
    }

    private static bool IsLdapScheme(string scheme) =>
        string.Equals(scheme, "ldap", StringComparison.OrdinalIgnoreCase)
        || string.Equals(scheme, "ldaps", StringComparison.OrdinalIgnoreCase);

    private List<string> OfferedSaslMechanismNames(TlsSession? tlsSession)
    {
        var isEncrypted = tlsSession is not null;

        return [.. saslMechanisms
            .Where(mechanism => MayUseSaslMechanism(mechanism, isEncrypted) && CanIdentifyClient(mechanism, tlsSession))
            .Select(mechanism => mechanism.Name)];
    }

    /// <summary>
    /// Starts the exchange of the mechanism <paramref name="start"/> names, matched
    /// case-insensitively: refused as <see cref="SaslLoginOutcome.RefusedMechanism"/> when it is
    /// unknown, not accepted, <c>EXTERNAL</c> on a connection with no TLS client certificate, or
    /// <c>GSSAPI</c> with no Kerberos acceptor, or <c>GSS-SPNEGO</c> where no security layer can follow or
    /// <c>--auth</c> does not accept <c>negotiate</c>,
    /// and as <see cref="SaslLoginOutcome.RefusedPlaintext"/> when it is
    /// plain-text on an unencrypted connection without <c>--allow-plaintext-auth</c> or
    /// <c>--allow-anonymous</c> (ADR-0049, sections 1 and 5).
    /// </summary>
    /// <param name="start">How the client started.</param>
    /// <returns>The exchange.</returns>
    public ISaslExchange StartSaslExchange(SaslExchangeStart start)
    {
        ArgumentNullException.ThrowIfNull(start);

        var mechanism = FindSaslMechanism(start);
        if (mechanism is null || !CanIdentifyClient(mechanism, start.TlsSession))
        {
            return new RefusedSaslExchange(SaslLoginOutcome.RefusedMechanism);
        }

        return settings.AllowAnonymous || MayUseSaslMechanism(mechanism, start.TlsSession is not null)
            ? mechanism.Start(new SaslExchangeContext(
                this, start.Scheme, mechanism.Name, start.InitialResponse, start.TlsSession?.ClientCertificate, start.CanCarrySecurityLayer, start.Exchange, start.CanCarryAdditionalSuccessData))
            : new RefusedSaslExchange(SaslLoginOutcome.RefusedPlaintext);
    }

    // GSS-SPNEGO runs only where a security layer can follow, and only when --auth accepts negotiate.
    private SaslMechanism? FindSaslMechanism(SaslExchangeStart start)
    {
        if (string.Equals(start.Mechanism, SaslMechanism.GssSpnego.Name, StringComparison.OrdinalIgnoreCase))
        {
            return start.CanCarrySecurityLayer && settings.AcceptedMethods.Contains(AuthenticationMethod.Negotiate)
                ? SaslMechanism.GssSpnego
                : null;
        }

        return saslMechanisms.FirstOrDefault(
            mechanism => string.Equals(mechanism.Name, start.Mechanism, StringComparison.OrdinalIgnoreCase));
    }

    // A mechanism that sends no plain-text secret may be used on any connection (ADR-0049, section 1).
    private bool MayUseSaslMechanism(SaslMechanism mechanism, bool isEncrypted) =>
        OffersPlaintextSecrets(isEncrypted || !AuthenticationMethods.SendsPlaintextSecret(mechanism.Method));

    // EXTERNAL's client is its TLS client certificate, so it needs one, and GSSAPI's is its Kerberos
    // ticket, so it needs the --keytab acceptor, even under --allow-anonymous (ADR-0049, sections 2
    // and 4; ADR-0057, decision 9).
    private bool CanIdentifyClient(SaslMechanism mechanism, TlsSession? tlsSession) => mechanism.Method switch
    {
        AuthenticationMethod.External => tlsSession?.ClientCertificate is not null,
        AuthenticationMethod.Gssapi => settings.KerberosAcceptor is not null,
        _ => true,
    };

    /// <summary>
    /// POP3 <c>APOP</c>, RFC 1939 section 7 (ADR-0049, sections 5 and 7):
    /// <see cref="SaslLoginOutcome.RefusedMechanism"/> when <c>--auth</c> does not accept it,
    /// <see cref="SaslLoginOutcome.AcceptedUnchecked"/> under <c>--allow-anonymous</c>, and otherwise
    /// the digest checked as 32 hex digits of MD5 over the timestamp's bytes then the password's
    /// UTF-8 bytes, compared in fixed time; a refusal is answered after <see cref="RefusalDelay"/>.
    /// </summary>
    /// <param name="login">The login, with the timestamp this connection's greeting carried.</param>
    /// <param name="cancellationToken">Cancels the check and the refusal delay.</param>
    /// <returns>How the login ended; never a challenge.</returns>
    public async ValueTask<SaslLoginStep> CheckApopLoginAsync(ApopLogin login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(login);
        cancellationToken.ThrowIfCancellationRequested();

        if (!settings.AcceptedMethods.Contains(AuthenticationMethod.Apop))
        {
            return RefusedApop;
        }

        if (settings.AllowAnonymous)
        {
            return AcceptedApopUnchecked;
        }

        var user = string.IsNullOrEmpty(login.UserName) ? null : login.UserName;
        var account = settings.Accounts.FindChallengeResponseAccount(user);
        byte[] digested = [.. Encoding.UTF8.GetBytes(login.Timestamp), .. account.Password];
        var matches = Md5HexDigest.Matches(settings.Accounts.SecretComparer, MD5.HashData(digested), login.Digest);
        var acceptedAccountName = matches ? account.AccountName : null;
        if (await ConcludeCheckedLoginAsync(login.Scheme, ApopMethod, user, acceptedAccountName, login.Exchange, cancellationToken).ConfigureAwait(false))
        {
            return new SaslLoginStep(
                SaslLoginOutcome.Accepted, ReadOnlyMemory<byte>.Empty, account.AccountName, new CheckedLogin(ApopMethod, user, true));
        }

        await WaitRefusalDelayAsync(cancellationToken).ConfigureAwait(false);

        return new SaslLoginStep(
            SaslLoginOutcome.RefusedCredentials, ReadOnlyMemory<byte>.Empty, null, new CheckedLogin(ApopMethod, user, false));
    }

    /// <summary>
    /// An SSH <c>none</c> request (ADR-0051, section 6): <see cref="SshLoginOutcome.AcceptedUnchecked"/>
    /// under <c>--allow-anonymous</c>, otherwise <see cref="SshLoginOutcome.Refused"/>; never
    /// delayed, never noted.
    /// </summary>
    /// <param name="login">The request as the client sent it.</param>
    /// <returns>Whether the client is logged in without a credential.</returns>
    public SshLoginVerdict CheckSshNoneLogin(SshNoneLogin login)
    {
        ArgumentNullException.ThrowIfNull(login);

        return settings.AllowAnonymous ? SshAcceptedUnchecked : SshRefusedUnchecked;
    }

    /// <summary>
    /// An SSH <c>password</c> request or <c>keyboard-interactive</c> answer (ADR-0051, section 6):
    /// <see cref="SshLoginOutcome.AcceptedUnchecked"/> under <c>--allow-anonymous</c>; otherwise
    /// checked against the named accounts, and the <see cref="AuthenticationSettings.LdapAccountSource"/>
    /// for a name they do not hold, asked about the <see cref="AuthenticationSettings.ForScheme"/> view's
    /// scheme (<see cref="SshLoginScheme"/> on settings that are no view), whatever
    /// <c>--allow-plaintext-auth</c> says, and a refusal - wrong password, unknown user, no accounts -
    /// answered alike after <see cref="RefusalDelay"/>. Either way the verdict carries the login note.
    /// </summary>
    /// <param name="login">The login as the client sent it.</param>
    /// <param name="cancellationToken">Cancels the check and the refusal delay.</param>
    /// <returns>Whether the login is accepted.</returns>
    public async ValueTask<SshLoginVerdict> CheckSshPasswordLoginAsync(
        SshPasswordLogin login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(login);
        cancellationToken.ThrowIfCancellationRequested();

        if (settings.AllowAnonymous)
        {
            return SshAcceptedUnchecked;
        }

        var checkStartedAt = timeProvider.GetUtcNow();
        var isAccepted = await PasswordCheck
            .CheckAsync(settings.DirectorySchemeFor(SshLoginScheme), login.UserName, login.Password, cancellationToken)
            .ConfigureAwait(false);

        return await DecideSshLoginAsync(isAccepted, login.Method, login.UserName, login.Exchange, cancellationToken, checkStartedAt).ConfigureAwait(false);
    }

    /// <summary>
    /// An SSH <c>publickey</c> request (ADR-0051, sections 6 and 7). Under <c>--allow-anonymous</c> a
    /// query is <see cref="SshLoginOutcome.KeyAcceptable"/> and a signed request
    /// <see cref="SshLoginOutcome.AcceptedUnchecked"/>. Otherwise a query is
    /// <see cref="SshLoginOutcome.KeyAcceptable"/> when the key is authorized for the user and
    /// <see cref="SshLoginOutcome.Refused"/> when not, undelayed and unnoted; a signed request is
    /// accepted only when the server verified its signature and the key is authorized, and refused
    /// after <see cref="RefusalDelay"/> otherwise, with the login note either way.
    /// </summary>
    /// <param name="login">The login as the client sent it, with the server's verdict on its signature.</param>
    /// <param name="cancellationToken">Cancels the check and the refusal delay.</param>
    /// <returns>Whether the key is acceptable or the login accepted.</returns>
    public async ValueTask<SshLoginVerdict> CheckSshPublicKeyLoginAsync(
        SshPublicKeyLogin login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(login);
        cancellationToken.ThrowIfCancellationRequested();

        var isQuery = login.Proof == SshPublicKeyProof.None;
        if (settings.AllowAnonymous)
        {
            return isQuery ? SshKeyAcceptable : SshAcceptedUnchecked;
        }

        var isAuthorized = settings.AuthorizedKeys.IsAuthorized(login.UserName, login.PublicKeyBlob.Span);
        if (isQuery)
        {
            return isAuthorized ? SshKeyAcceptable : SshRefusedUnchecked;
        }

        var isAccepted = isAuthorized & login.Proof == SshPublicKeyProof.ValidSignature;

        return await DecideSshLoginAsync(isAccepted, SshPublicKeyMethod, login.UserName, login.Exchange, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<SshLoginVerdict> DecideSshLoginAsync(
        bool isAccepted, string method, string? userName, LoginExchange? exchange, CancellationToken cancellationToken, DateTimeOffset? checkStartedAt = null)
    {
        var acceptedAccountName = isAccepted ? userName : null;
        if (await ConcludeCheckedLoginAsync(SshLoginScheme, method, userName, acceptedAccountName, exchange, cancellationToken).ConfigureAwait(false))
        {
            return new SshLoginVerdict(SshLoginOutcome.Accepted, userName, new CheckedLogin(method, userName, true));
        }

        await WaitRefusalDelayAsync(cancellationToken, checkStartedAt).ConfigureAwait(false);

        return new SshLoginVerdict(SshLoginOutcome.Refused, null, new CheckedLogin(method, userName, false));
    }

    /// <summary>
    /// An SMB session setup's NTLMv1 login (ADR-0073, decision 3):
    /// <see cref="SmbLoginOutcome.AcceptedUnchecked"/> under <c>--allow-anonymous</c>, whatever was
    /// sent; <see cref="SmbLoginOutcome.Refused"/> unchecked, undelayed and unnoted when <c>--auth</c>
    /// does not accept <c>ntlmv1</c>; otherwise the NT response checked in fixed time against
    /// <c>DESL</c> of the server challenge under the NT hash upstream curl computes from the
    /// password of the account the user names, the domain ignored and the LM response unread, on a
    /// connection with or without TLS. An unknown user is checked against a dummy account, and a
    /// refusal - wrong response, unknown user, no accounts - is answered alike after
    /// <see cref="RefusalDelay"/>. A checked verdict carries the login note.
    /// </summary>
    /// <param name="login">The session setup as the client sent it, with the server challenge.</param>
    /// <param name="cancellationToken">Cancels the check and the refusal delay.</param>
    /// <returns>Whether the login is accepted.</returns>
    public async ValueTask<SmbLoginVerdict> CheckSmbNtlmV1LoginAsync(SmbNtlmV1Login login, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(login);
        cancellationToken.ThrowIfCancellationRequested();

        if (settings.AllowAnonymous)
        {
            return SmbAcceptedUnchecked;
        }

        if (!settings.AcceptedMethods.Contains(AuthenticationMethod.NtlmV1))
        {
            return SmbRefusedUnchecked;
        }

        var account = settings.Accounts.FindNtlmAccount(login.UserName);
        var expected = NtlmV1Calculation.ComputeResponse(
            account.NtHashes[NtlmPasswordHashes.WidenedUtf8Index], login.ServerChallenge.Span);
        var matches = settings.Accounts.SecretComparer.FixedTimeEquals(expected, login.NtResponse.Span);
        var acceptedAccountName = matches ? account.AccountName : null;
        if (await ConcludeCheckedLoginAsync(SmbLoginScheme, SmbNtlmV1Method, login.UserName, acceptedAccountName, login.Exchange, cancellationToken).ConfigureAwait(false))
        {
            return new SmbLoginVerdict(
                SmbLoginOutcome.Accepted, account.AccountName, new CheckedLogin(SmbNtlmV1Method, login.UserName, true));
        }

        await WaitRefusalDelayAsync(cancellationToken).ConfigureAwait(false);

        return new SmbLoginVerdict(SmbLoginOutcome.Refused, null, new CheckedLogin(SmbNtlmV1Method, login.UserName, false));
    }

    /// <summary>
    /// Gets the settings this policy judges by, as given to its constructor: the account book,
    /// <c>--allow-anonymous</c> and <c>--allow-plaintext-auth</c>, the accepted methods, the
    /// authorized keys, the Kerberos acceptor, the LDAP account source and
    /// <see cref="AuthenticationSettings.RequiresLoginWithoutAccounts"/>.
    /// </summary>
    public AuthenticationSettings Settings => settings;

    /// <summary>
    /// The password check of the logins that ask the accounts and then the LDAP account source (ADR-0149, decision 2).
    /// </summary>
    internal AccountBookAndDirectoryPasswordCheck PasswordCheck { get; }

    /// <summary>
    /// Where a SASL challenge's random bytes come from.
    /// </summary>
    internal ISaslNonceSource NonceSource { get; }

    internal INtlmServerChallengeSource NtlmServerChallenges { get; }

    /// <summary>
    /// A <c>CRAM-MD5</c> challenge, RFC 2195's <c>msg-id</c> form: <c>&lt;</c>, 16 lower-case hex
    /// digits of random, <c>.</c>, the Unix time in seconds, <c>@surl&gt;</c> (ADR-0049, section 5).
    /// </summary>
    /// <returns>The challenge.</returns>
    internal string CreateTimestamp() =>
        $"<{Convert.ToHexStringLower(NonceSource.CreateNonce(TimestampNonceLength))}.{timeProvider.GetUtcNow().ToUnixTimeSeconds()}@surl>";

    internal IReadOnlyList<IHttpAuthenticationMethod> HttpMethods => httpMethods;

    /// <summary>
    /// The AWS Signature Version 4 check of a request naming its
    /// <see cref="HttpAuthenticationRequest.AwsSigV4Service"/> (the S3 server's), which
    /// <c>--auth</c> does not decide (ADR-0108 decision 4.3).
    /// </summary>
    internal AwsSigV4AuthenticationMethod ServiceSignatureVerifier { get; }

    /// <summary>
    /// The check of a request naming its <see cref="HttpAuthenticationRequest.AzureStorage"/> (the
    /// Azure Storage servers): a bearer token, Shared Key or a shared access signature, which
    /// <c>--auth</c> does not decide (ADR-0109 decision 3).
    /// </summary>
    internal AzureStorageVerifier AzureStorageVerifier { get; }

    /// <summary>
    /// Cloud Storage's V4 HMAC check of a request naming
    /// <see cref="GoogleV4HmacAuthenticationMethod.Service"/> (the <c>gs</c> server's, ADR-0110
    /// decision 3.3), which <c>--auth</c> does not decide either.
    /// </summary>
    internal IHttpCredentialVerifier GoogleV4HmacVerifier { get; }

    /// <summary>
    /// The verifier for a request naming <paramref name="service"/> whose <c>Authorization</c>
    /// scheme is <paramref name="scheme"/>: Cloud Storage's for <c>storage</c>, and only with the
    /// <c>GOOG4-HMAC-SHA256</c> scheme; Signature Version 4's for every other service.
    /// </summary>
    /// <param name="service">The request's <see cref="HttpAuthenticationRequest.AwsSigV4Service"/>.</param>
    /// <param name="scheme">The <c>Authorization</c> scheme as received.</param>
    /// <returns>The verifier, or <see langword="null"/> when the scheme is not the service's.</returns>
    internal IHttpCredentialVerifier? FindServiceSignatureVerifier(string service, string scheme)
    {
        if (service != GoogleV4HmacAuthenticationMethod.Service)
        {
            return ServiceSignatureVerifier;
        }

        return string.Equals(scheme, GoogleV4HmacAuthenticationMethod.Scheme, StringComparison.OrdinalIgnoreCase)
            ? GoogleV4HmacVerifier
            : null;
    }

    // HTTP Basic asks the directory too, so a method list that holds Basic is rebuilt around the source (ADR-0149, decision 2).
    private static IHttpAuthenticationMethod AskingTheDirectory(IHttpAuthenticationMethod method, AuthenticationSettings settings) =>
        settings.LdapAccountSource is { } directory && method is BasicAuthenticationMethod basic
            ? basic.WithDirectory(directory, settings.DirectorySchemeFor(HttpLoginScheme))
            : method;

    /// <summary>
    /// When a password check starts, which the refusal delay is counted from.
    /// </summary>
    /// <returns>The clock's time now.</returns>
    internal DateTimeOffset StartCheck() => timeProvider.GetUtcNow();

    /// <summary>
    /// Waits <see cref="RefusalDelay"/>, counted from <paramref name="checkStartedAt"/> when given, so a
    /// slow directory does not stack its latency on the delay (ADR-0149, decision 6).
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <param name="checkStartedAt">When the check started, or <see langword="null"/> for the whole delay.</param>
    /// <returns>The wait.</returns>
    internal Task WaitRefusalDelayAsync(CancellationToken cancellationToken, DateTimeOffset? checkStartedAt = null)
    {
        var remaining = checkStartedAt is { } started ? RefusalDelay - (timeProvider.GetUtcNow() - started) : RefusalDelay;

        return remaining > TimeSpan.Zero ? DelayRefusalAsync(remaining, cancellationToken) : Task.CompletedTask;
    }

    // The delay ends early, not failed, when the server stops (BL-2818): the refusal is then answered at once.
    private async Task DelayRefusalAsync(TimeSpan remaining, CancellationToken cancellationToken)
    {
        using var stoppedOrCancelled = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken, settings.RefusalDelayStop.Token);
        try
        {
            await Task.Delay(remaining, timeProvider, stoppedOrCancelled.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    internal bool OffersPlaintextSecrets(bool isEncrypted) => isEncrypted || settings.AllowPlaintextAuthentication;

    private PasswordLoginVerdict JudgePasswordLogin(PasswordLogin login)
    {
        if (settings.AllowAnonymous)
        {
            return PasswordLoginVerdict.AcceptedUnchecked;
        }

        if (login.Password is not null && !OffersPlaintextSecrets(login.TlsSession is not null))
        {
            return PasswordLoginVerdict.RefusedPlaintext;
        }

        if (login.UserName is null)
        {
            return PasswordLoginVerdict.RefusedAnonymous;
        }

        var isMatch = login.IsToken
            ? settings.Accounts.CheckBearerToken(login.Password.GetValueOrDefault().Span)
            : settings.Accounts.CheckPassword(login.UserName, login.Password.GetValueOrDefault().Span);

        return isMatch
            ? PasswordLoginVerdict.Accepted
            : PasswordLoginVerdict.RefusedCredentials;
    }
}
