using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ldap;

/// <summary>
/// The LDAPv3 server (RFC 4511) upstream curl's <c>ldap://</c> and <c>ldaps://</c> transfers talk
/// to: answers simple, SASL and Sicily binds, <c>StartTLS</c>, searches, compares, unbind and
/// abandon from a directory LDAP clients cannot change, as ADR-0072 decisions 2 to 7 say. The host
/// can change it, in memory only, through <see cref="SeedDirectoryEntries"/>,
/// <see cref="ResetDirectory"/> and <see cref="RestoreDirectory"/> (ADR-0158).
/// </summary>
/// <remarks>
/// <para>
/// <b>Simple binds.</b> A simple bind is checked through
/// <see cref="IAuthenticationPolicy.CheckPasswordLoginAsync"/>, its name mapped to an account
/// (a plain name as sent; a DN's leftmost <c>uid</c> or <c>cn</c> value): accepted,
/// <c>success</c>; a wrong password, no such user or no accounts, <c>invalidCredentials</c>
/// (49) after the policy's delay; a password over an unencrypted connection without
/// <c>--allow-plaintext-auth</c>, <c>confidentialityRequired</c> (13), unchecked; an anonymous
/// bind, <c>success</c> under <c>--allow-anonymous</c> and <c>inappropriateAuthentication</c>
/// (48) otherwise; a name with an empty password, <c>unwillingToPerform</c> (53). A version 2
/// bind - <c>WinLDAP</c>'s retry of a refused one - is answered as version 3, any other version
/// <c>protocolError</c> (2). A bind resets the connection's identity.
/// </para>
/// <para>
/// <b>SASL and Sicily binds.</b> A SASL bind runs one <see cref="ISaslExchange"/> of the
/// <see cref="ISaslAuthenticationPolicy"/>, which decides every step: a challenge is
/// <c>saslBindInProgress</c> (14) with it as <c>serverSaslCreds</c>, and the next bind naming the
/// same mechanism continues the exchange; an accepted login is <c>success</c>, with the
/// mechanism's additional data as <c>serverSaslCreds</c>; refused credentials
/// <c>invalidCredentials</c> (49); a plain-text mechanism without TLS
/// <c>confidentialityRequired</c> (13); a mechanism not offered <c>authMethodNotSupported</c> (7).
/// <c>WinLDAP</c>'s Sicily binds for <c>--ntlm</c> are the <c>NTLM</c> exchange: package
/// discovery (<c>[9]</c>) answered with <c>NTLM</c> as the matched DN when the policy offers it,
/// <c>[10]</c>'s <c>CHALLENGE_MESSAGE</c> answered <c>success</c> with it as the matched DN, and
/// <c>[11]</c> continuing it; a <c>[11]</c> with no <c>[10]</c> before it is <c>protocolError</c>.
/// Any other bind abandons the exchange in progress. The root DSE lists the policy's mechanisms
/// for the connection's TLS state as <c>supportedSASLMechanisms</c>.
/// </para>
/// <para>
/// <b>The security layer.</b> A login that negotiated an <see cref="ISaslSecurityLayer"/> -
/// NTLM sealing or signing, <c>DIGEST-MD5</c>'s integrity or confidentiality - protects every
/// message after its <c>success</c>, in both directions, each as one buffer: a 4-byte big-endian
/// length, then the protected bytes. A buffer past <see cref="ExchangeLimits.MaxMessageBytes"/>
/// or the layer's maximum, or one the layer refuses, closes the connection with no reply.
/// </para>
/// <para>
/// <b>TLS.</b> A server constructed with a TLS upgrade available offers <c>StartTLS</c> on a
/// connection not yet TLS, listing it in the root DSE's <c>supportedExtension</c>: answered
/// <c>success</c> with its name, every byte read past the request discarded, then the connection
/// upgraded; during a SASL bind or inside a security layer it is <c>operationsError</c> (1), as
/// it is on a connection already TLS whether or not an upgrade is available. Only when no
/// upgrade is available is it, on a connection not yet TLS, an unknown extended operation,
/// <c>protocolError</c> with no name. <c>Surl.Composition</c> says an upgrade is available when a
/// certificate is configured (<c>--cert</c>, <c>--self-signed</c>) or TLS-SRP is served
/// (<c>ServerTlsComposition.IsTlsUpgradeAvailable</c>; ADR-0122 decision 5). The server tells TLS
/// by <see cref="IConnection.TlsSession"/>, never by the scheme, so it serves <c>ldaps</c> when
/// registered for it through the engine's implicit TLS.
/// </para>
/// <para>
/// <b>Operations.</b> A search other than the root DSE's - whose base is empty or only spaces,
/// both being the empty DN - needs a bound connection, or <c>--allow-anonymous</c>; otherwise it is answered <c>insufficientAccessRights</c> (50),
/// <c>bind first</c>, whether or not its base exists. Compare follows the same rule. Add,
/// delete, modify and modify DN are <c>unwillingToPerform</c>, bound or not; an extended
/// operation other than <c>StartTLS</c> is <c>protocolError</c> with no name; abandon has no
/// answer, operations being answered in order; unbind closes the connection. A critical
/// control on a request that has a response is answered <c>unavailableCriticalExtension</c>
/// (12), before the bind check and any fault rule; abandon and unbind ignore it. An unknown
/// operation or a message that does not decode is answered with the Notice of Disconnection
/// <c>protocolError</c> and the connection is closed. A matching fault rule can change the
/// result code or drop the connection: searches (the root DSE's too), compares and writes, and
/// no other operations, are put to the fault plan at its command stage, after the bind check
/// where one applies (the root DSE's search and writes have none). A matching <c>error</c>
/// rule's <c>&lt;resultCode&gt; &lt;diagnostic&gt;</c> replaces the result, with no entry; <c>drop</c>
/// aborts the connection with no response; <c>delay</c> holds the response, then answers as
/// usual. An <c>error</c> reply that does not fit, or a rule of another kind, is noted and not
/// applied (ADR-0139, ADR-0141).
/// </para>
/// <para>
/// <b>Limits.</b> A message longer than <see cref="ExchangeLimits.MaxMessageBytes"/> is
/// refused by its BER length before its body is read, with the Notice of Disconnection
/// <c>protocolError</c>; a first message not whole within the time the first head clock has
/// left (<see cref="ExchangeContext.GetFirstHeadTimeLeft"/>: all of
/// <see cref="ExchangeLimits.HeadTimeout"/> when the context carries no clock start) closes the
/// connection with nothing sent. A <c>StartTLS</c> handshake has one whole head timeout of its
/// own, from the upgrade call; past it the exchange ends with nothing more written and no
/// reset (ADR-0006, Amendment 6). No message after the first has a head timeout, after an
/// upgrade too. An exchange the engine cancels for its idle timeout or maximum duration
/// (<see cref="ExchangeContext.IsCancelledForALimit"/>) gets the Notice of Disconnection
/// <c>unavailable</c> (52) within <see cref="LimitReplyWriteDeadline"/>, protected inside a
/// security layer, except during a <c>StartTLS</c> handshake, where the cancelled handshake has
/// left the connection unusable: the exchange then ends with nothing more written, no reset and
/// no exception, and notes that the limit ended it. One cancelled at shutdown ends with no
/// farewell (ADR-0059).
/// </para>
/// </remarks>
public sealed class LdapProtocolServer : IConnectionProtocolServer, IExchangeBytesRedactingServer
{
    /// <summary>
    /// How long a Notice of Disconnection may take to write (ADR-0006, section 5).
    /// </summary>
    public static readonly TimeSpan LimitReplyWriteDeadline = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The deepest a search filter may nest <c>and</c>, <c>or</c> and <c>not</c>; a deeper one
    /// is a malformed message.
    /// </summary>
    internal const int MaxFilterDepth = 64;

    private readonly LdapDirectory directory;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly ISaslAuthenticationPolicy saslAuthenticationPolicy;
    private readonly bool isTlsUpgradeAvailable;

    /// <summary>
    /// Creates an LDAP server over an empty directory, as in-memory mode serves (ADR-0072
    /// decision 1). Until the host seeds it (<see cref="SeedDirectoryEntries"/>), a connection
    /// allowed to search - bound, or under <c>--allow-anonymous</c> - gets <c>noSuchObject</c>
    /// for a base that is an RFC 4514 DN other than the root DSE's, unless a critical control,
    /// or an <c>error</c> or <c>drop</c> fault rule, comes first (see the class remarks).
    /// </summary>
    /// <param name="authenticationPolicy">Judges every simple bind, and says whether an unbound connection may read.</param>
    /// <param name="saslAuthenticationPolicy">Offers the SASL mechanisms and runs every SASL and Sicily bind.</param>
    /// <param name="timeProvider">The clock a search's <c>timeLimit</c> is measured by.</param>
    /// <param name="isTlsUpgradeAvailable">Whether a TLS upgrade is available (a certificate is configured or TLS-SRP is served), so <c>StartTLS</c> can upgrade a plaintext connection; when not, <c>StartTLS</c> on one is an unknown extended operation.</param>
    /// <param name="events">Where the directory publishes its seeds, resets and restores; nowhere when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException">A policy is <see langword="null"/>.</exception>
    public LdapProtocolServer(IAuthenticationPolicy authenticationPolicy, ISaslAuthenticationPolicy saslAuthenticationPolicy, TimeProvider timeProvider, bool isTlsUpgradeAvailable = false, ISurlEventPublisher? events = null)
        : this(new LdapDirectory([], timeProvider, events: events), authenticationPolicy, saslAuthenticationPolicy, isTlsUpgradeAvailable)
    {
    }

    /// <summary>
    /// Creates an LDAP server over <paramref name="directory"/>.
    /// </summary>
    /// <param name="directory">The entries searches and compares read.</param>
    /// <param name="authenticationPolicy">Judges every simple bind, and says whether an unbound connection may read.</param>
    /// <param name="saslAuthenticationPolicy">Offers the SASL mechanisms and runs every SASL and Sicily bind.</param>
    /// <param name="isTlsUpgradeAvailable">Whether a TLS upgrade is available (a certificate is configured or TLS-SRP is served), so <c>StartTLS</c> can upgrade a plaintext connection; when not, <c>StartTLS</c> on one is an unknown extended operation.</param>
    internal LdapProtocolServer(
        LdapDirectory directory,
        IAuthenticationPolicy authenticationPolicy,
        ISaslAuthenticationPolicy saslAuthenticationPolicy,
        bool isTlsUpgradeAvailable = false)
    {
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(saslAuthenticationPolicy);

        this.directory = directory;
        this.authenticationPolicy = authenticationPolicy;
        this.saslAuthenticationPolicy = saslAuthenticationPolicy;
        this.isTlsUpgradeAvailable = isTlsUpgradeAvailable;
    }

    /// <summary>
    /// Loads the directory from <paramref name="directoryFile"/> and creates an LDAP server over
    /// it, as surl does at start with <c>--directory</c>, after the data-directory lock and before
    /// any listener binds (ADR-0072 decision 1, ADR-0031 decision 7). A missing file loads no
    /// entries: the directory is then empty only while the host has seeded none into it through
    /// <see cref="SeedDirectoryEntries"/>.
    /// </summary>
    /// <param name="directoryFile">The directory's file.</param>
    /// <param name="authenticationPolicy">Judges every simple bind, and says whether an unbound connection may read.</param>
    /// <param name="saslAuthenticationPolicy">Offers the SASL mechanisms and runs every SASL and Sicily bind.</param>
    /// <param name="timeProvider">The clock a search's <c>timeLimit</c> is measured by.</param>
    /// <param name="isTlsUpgradeAvailable">Whether a TLS upgrade is available (a certificate is configured or TLS-SRP is served), so <c>StartTLS</c> can upgrade a plaintext connection; when not, <c>StartTLS</c> on one is an unknown extended operation.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="events">Where the directory publishes its seeds, resets and restores; nowhere when <see langword="null"/>.</param>
    /// <returns>The server.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="LdapDirectoryLoadException">The file cannot be read, or cannot be the directory.</exception>
    public static async Task<LdapProtocolServer> LoadAsync(
        LdapDirectoryFile directoryFile,
        IAuthenticationPolicy authenticationPolicy,
        ISaslAuthenticationPolicy saslAuthenticationPolicy,
        TimeProvider timeProvider,
        bool isTlsUpgradeAvailable = false,
        CancellationToken cancellationToken = default,
        ISurlEventPublisher? events = null)
    {
        ArgumentNullException.ThrowIfNull(directoryFile);
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(saslAuthenticationPolicy);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var directory = await directoryFile.LoadAsync(timeProvider, cancellationToken: cancellationToken, events: events);
        return new LdapProtocolServer(directory, authenticationPolicy, saslAuthenticationPolicy, isTlsUpgradeAvailable);
    }

    /// <summary>
    /// The schemes answered: <c>ldap</c>. <c>ldaps</c> is the same exchange inside TLS from the
    /// first byte, which the engine's implicit TLS gives it (ADR-0072 decision 5).
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["ldap"]);

    /// <summary>
    /// Creates the redactor that writes a simple bind's password and a SASL <c>PLAIN</c> bind's
    /// credentials as <c>****</c> in the exchange log (ADR-0182). Other messages are logged unchanged.
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) => new LdapBindBytesRedactor();

    /// <summary>
    /// Answers every message on <paramref name="connection"/> until the client unbinds or closes
    /// it, a message is refused with the Notice of Disconnection, or a limit ends it.
    /// </summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        return new LdapSession(connection, context, directory, authenticationPolicy, saslAuthenticationPolicy, isTlsUpgradeAvailable).RunAsync();
    }

    /// <summary>
    /// Adds LDIF content records to the directory, all or none (ADR-0158 decision 3). A seed is lost by
    /// <see cref="ResetDirectory"/> unless <paramref name="keepOnReset"/> is set.
    /// </summary>
    /// <param name="ldif">LDIF content records.</param>
    /// <param name="keepOnReset">Whether <see cref="ResetDirectory"/> returns to a set holding these entries too; they must then be addable to that set too, and an entry with a parent among the live entries needs that parent in that set.</param>
    /// <exception cref="ArgumentNullException"><paramref name="ldif"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The text is not LDIF content the directory, or for a kept seed the set <see cref="ResetDirectory"/> returns to,
    /// can add. Neither set changes and nothing is published.
    /// </exception>
    public void SeedDirectoryEntries(string ldif, bool keepOnReset = false) => directory.SeedEntries(ldif, keepOnReset);

    /// <summary>
    /// Writes the directory as LDIF (ADR-0164 decision 9): publishes nothing, asks no fault rule, omits every
    /// <c>userPassword</c> value.
    /// </summary>
    /// <returns>The LDIF text.</returns>
    public string ExportDirectoryLdif() => directory.ExportLdif();

    /// <summary>
    /// Returns the directory to its configured entries - those the server was built with, then every kept seed's -
    /// and drops every other (ADR-0158 decision 4).
    /// </summary>
    public void ResetDirectory() => directory.Reset();

    /// <summary>
    /// Copies the directory's entries (ADR-0158 decision 5).
    /// </summary>
    /// <returns>The snapshot, good for this server's directory only.</returns>
    public LdapDirectorySnapshot TakeDirectorySnapshot() => directory.TakeSnapshot();

    /// <summary>
    /// Replaces the directory's entries with <paramref name="snapshot"/>'s.
    /// </summary>
    /// <param name="snapshot">A snapshot this server took.</param>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Another server took the snapshot.</exception>
    public void RestoreDirectory(LdapDirectorySnapshot snapshot) => directory.Restore(snapshot);
}
