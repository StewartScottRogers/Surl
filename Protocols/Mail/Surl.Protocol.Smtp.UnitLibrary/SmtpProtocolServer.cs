using Surl.LineProtocol;
using Surl.MailStore;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Smtp;

/// <summary>
/// The SMTP server (RFC 5321): greets the client, answers <c>EHLO</c>, <c>HELO</c>,
/// <c>STARTTLS</c>, <c>AUTH</c>, <c>MAIL</c>, <c>RCPT</c>, <c>DATA</c>, <c>RSET</c>, <c>NOOP</c>,
/// <c>VRFY</c>, <c>EXPN</c>, <c>HELP</c> and <c>QUIT</c>, and delivers each accepted message into
/// the shared mail store. ADR-0053 records every reply.
/// </summary>
/// <remarks>
/// <para>
/// <b>Replies.</b> The greeting is <c>220 surl ESMTP ready</c>. Most replies are fixed text;
/// these vary. <c>EHLO</c>'s capabilities are <c>SIZE</c> with the <c>--max-filesize</c> value,
/// <c>8BITMIME</c>, <c>SMTPUTF8</c>, <c>PIPELINING</c> and <c>ENHANCEDSTATUSCODES</c>, then
/// <c>STARTTLS</c> and <c>AUTH</c> lines that follow the connection's TLS state and the mail
/// authentication policy's offer (TLS and Logins, below). <c>AUTH</c>'s <c>334</c> carries the
/// policy's challenge in base64. A fault rule gives its own reply (Faults, below). A challenge
/// can carry the peer's bytes: when <c>--auth</c> accepts a SCRAM mechanism, the
/// <c>server-first-message</c> holds the client's nonce followed by the server's, so the
/// client's nonce is sent back to it, base64 encoded. Every
/// reply of the server's own carries an enhanced status code except these: the greeting
/// <c>220</c>; <c>EHLO</c>'s multi-line <c>250</c>; <c>HELO</c>'s <c>250 surl Hello</c>; the
/// <c>501 Syntax</c> reply to an <c>EHLO</c> or <c>HELO</c> with no argument or one holding a
/// control character; <c>DATA</c>'s <c>354</c>; and <c>AUTH</c>'s <c>334</c> continuation. A
/// fault rule's reply is sent as the rule gives it. <see cref="SmtpUpstreamTestCaseServer"/>
/// sends its case's text as written, and its own <c>501 Invalid address</c> and
/// <c>552 Message size too large</c> carry no enhanced status code either. <c>VRFY</c>
/// and <c>EXPN</c> answer <c>252</c> whatever name is asked, so no peer can enumerate accounts.
/// </para>
/// <para>
/// <b>TLS.</b> On a plaintext connection of a server that can upgrade, <c>EHLO</c> advertises
/// <c>STARTTLS</c>, which is answered <c>220</c>; every byte read past its line is discarded,
/// the connection is upgraded, and the session starts over (RFC 3207): no hello, no login, no
/// transaction. A server that cannot upgrade answers <c>454</c>, and a connection already on
/// TLS (after <c>STARTTLS</c>, or implicit <c>smtps</c>) <c>503</c>. A failed handshake ends
/// the exchange with the engine's note, and one that outlasts its head timeout (Limits, below)
/// with the server's. The server tells TLS by
/// <see cref="IConnection.TlsSession"/>, never by the scheme, so it serves <c>smtps</c> when
/// registered for it through the engine's implicit TLS.
/// </para>
/// <para>
/// <b>Logins.</b> <c>EHLO</c> advertises <c>AUTH</c> with the mail authentication policy's
/// SASL mechanisms for the connection's TLS state, and leaves the line out when there are none.
/// <c>AUTH</c> (RFC 4954), allowed after <c>EHLO</c>, once, outside a transaction, runs one
/// exchange the policy decides: each challenge is sent as <c>334</c> and base64, each response
/// decoded, <c>*</c> cancels (<c>501</c>), a response that is not base64 is <c>501</c>, and the
/// end is <c>235</c>, <c>535</c>, <c>538</c> or <c>504</c> (ADR-0049, section 7), the login note
/// written first. A session logged in may send mail, and its <c>Received</c> field says
/// <c>ESMTPA</c>; <c>STARTTLS</c> logs it out. A session not logged in asks the authentication
/// policy at its first <c>MAIL</c> about the login that carries no credentials; only
/// <see cref="PasswordLoginVerdict.AcceptedUnchecked"/> (<c>--allow-anonymous</c>) lets mail in,
/// and anything else is answered <c>530</c>.
/// </para>
/// <para>
/// <b>Delivery.</b> A recipient path maps to its owner as the store's
/// <see cref="MailboxStore.LookUpRecipient"/> says; a path with no domain is read as naming
/// surl's own. With a mail domain configured, a recipient outside every one is answered
/// <c>550 5.7.1 Relaying denied</c> (ADR-0102, decision 1.1). A recipient that names no account is answered as one that does, and its copy is
/// discarded. The stored message is <c>Return-Path</c> and <c>Received</c> trace fields, then the
/// body as unstuffed, streamed as it is read into a <see cref="PendingMessage"/> - the store's
/// pending file. Each owner's delivery event names, in
/// <see cref="StoreChangedEvent.DeliveredFor"/>, only the <c>RCPT</c> paths, as sent and in
/// <c>RCPT</c> order, that resolved to that owner; an alias's several owners are each delivered
/// to separately, and the anonymous owner gets one copy per recipient, naming that recipient's
/// path alone. With <see cref="MailboxStore.DeliveredToEnabled"/> (<c>--mail-delivered-to</c>)
/// and at least one deliverable recipient, each owner has its own pending message (each
/// recipient, for the anonymous owner), which has ahead of <c>Return-Path</c> one
/// <c>Delivered-To</c> line for each of those paths and for no other; the body is written to all
/// of them, and one <c>DeliverAsync</c> call delivers them (ADR-0053, Amendment 1).
/// <c>--max-filesize</c> bounds a whole message, trace fields and body, so the longest pending
/// message decides. A message the store refuses is answered
/// <c>452 4.3.1 Insufficient system storage</c> when the store is full;
/// <c>452 4.2.2 Mailbox full</c> when a recipient's mailbox would pass its quota, or an
/// out-of-space fault rule refuses the write, both found only after the body, never at
/// <c>RCPT</c> (ADR-0102, decision 1.4); <c>552 5.3.4 Message exceeds the size limit</c> when it
/// is past the store's <see cref="MailboxStore.MaxMessageBytes"/>; and
/// <c>451 4.3.0 Local error in processing</c> when its file cannot be written, the reason in a
/// note. Nothing is stored, for any recipient, and the session goes on.
/// </para>
/// <para>
/// <b>Faults.</b> Every recognized command, one answered <c>502</c> included, asks
/// <see cref="ExchangeContext.Faults"/> at <see cref="FaultStage.Command"/> before it is run
/// (ADR-0124, decision 4; ADR-0141); an unrecognized line, a SASL response in an <c>AUTH</c>
/// exchange, and a line <see cref="SmtpUpstreamTestCaseServer"/> answers with its case's
/// <c>REPLY</c> do not. An <see cref="FaultKind.Error"/> rule's reply
/// (<c>451 4.3.0 Local error in processing</c> when it has none) replaces the command's answer,
/// the command is not run, and the session goes on. A <see cref="FaultKind.Delay"/> rule holds
/// the answer for the rule's <c>ms</c> with the idle clock paused, then the command runs as
/// usual; a client that leaves during the hold is sent nothing, the command is not run, and the
/// session ends. A <see cref="FaultKind.Drop"/> rule aborts the connection with no answer and
/// ends the session.
/// </para>
/// <para>
/// <b>Limits.</b> A command line longer than <see cref="ExchangeLimits.MaxLineBytes"/> is
/// answered <c>500</c>, one not complete within its head clock <c>421</c>, and a body past
/// <c>--max-filesize</c> <c>552</c> with nothing stored; each then closes the connection, the
/// reply written within <see cref="LimitReplyWriteDeadline"/>. The head clocks (ADR-0006,
/// Amendment 6): the connection's first line has the time
/// <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> gives when <see cref="ServeAsync"/>
/// starts; every later line, an <c>AUTH</c> response included, has the whole
/// <see cref="ExchangeLimits.HeadTimeout"/> from its first byte; a <c>DATA</c> body is under
/// none. The handshake after <c>STARTTLS</c> has one whole head timeout from the upgrade call;
/// past it the exchange log notes it and the session ends with nothing more written and no
/// reset. An
/// exchange the engine cancels for a limit - its idle timeout or maximum duration, as
/// <see cref="ExchangeContext.IsCancelledForALimit"/> says - is answered <c>421 4.4.2 surl
/// Timeout, closing</c> within the same deadline, on that deadline alone; one cancelled at
/// shutdown ends with no farewell (ADR-0059). A limit's cancellation during the <c>STARTTLS</c>
/// handshake is the exception: a cancelled handshake leaves the connection unusable
/// (<see cref="IConnection.UpgradeToTlsAsync"/>), so the exchange log notes that the limit ended
/// the handshake, <see cref="ServeAsync"/> returns without throwing, and nothing more is written,
/// no <c>421</c> and no reset. Shutdown during the handshake throws
/// <see cref="OperationCanceledException"/> out of <see cref="ServeAsync"/> with no note. A
/// connection past a connection limit is answered <c>421</c> by <see cref="WriteRefusalAsync"/>.
/// </para>
/// </remarks>
public sealed class SmtpProtocolServer : IConnectionProtocolServer, IConnectionRefusalWriter, IExchangeBytesRedactingServer
{
    /// <summary>
    /// How long the reply to a line that is too long or late, or a message that is too large, may
    /// take to write (ADR-0006, section 5).
    /// </summary>
    public static readonly TimeSpan LimitReplyWriteDeadline = TimeSpan.FromSeconds(1);

    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly IMailAuthenticationPolicy mailAuthenticationPolicy;
    private readonly MailboxStore mailStore;
    private readonly bool isTlsUpgradeAvailable;
    private readonly MailUpstreamTestCaseReplies? caseReplies;

    /// <summary>
    /// Creates an SMTP server that delivers into <paramref name="mailStore"/>.
    /// </summary>
    /// <param name="authenticationPolicy">Decides whether a session may send mail without a login.</param>
    /// <param name="mailAuthenticationPolicy">
    /// Says which SASL mechanisms <c>EHLO</c> advertises in the connection's TLS state, and runs
    /// each <c>AUTH</c> exchange (ADR-0049, section 6). <c>Surl.Composition</c> passes the
    /// <c>smtp</c> scheme's one <c>AuthenticationPolicy</c> both here and as
    /// <paramref name="authenticationPolicy"/>.
    /// </param>
    /// <param name="mailStore">The mail store the SMTP, IMAP and POP3 servers share.</param>
    /// <param name="isTlsUpgradeAvailable">
    /// Whether a plaintext connection can be upgraded with <c>STARTTLS</c>: <see langword="true"/>
    /// when a server certificate is configured (<c>--cert</c> or <c>--self-signed</c>) or TLS-SRP
    /// is served (ADR-0122, decision 5), so <c>EHLO</c> advertises it and <c>STARTTLS</c> is
    /// answered <c>220</c> and upgraded; when <see langword="false"/>, <c>STARTTLS</c> is answered
    /// <c>454</c> (ADR-0053, decision 5).
    /// </param>
    public SmtpProtocolServer(IAuthenticationPolicy authenticationPolicy, IMailAuthenticationPolicy mailAuthenticationPolicy, MailboxStore mailStore, bool isTlsUpgradeAvailable = false)
        : this(authenticationPolicy, mailAuthenticationPolicy, mailStore, isTlsUpgradeAvailable, caseReplies: null)
    {
    }

    /// <summary>
    /// Creates an SMTP server that plays an upstream test case's reply as well
    /// (<see cref="SmtpUpstreamTestCaseServer"/>), or none when <paramref name="caseReplies"/> is
    /// <see langword="null"/>.
    /// </summary>
    internal SmtpProtocolServer(
        IAuthenticationPolicy authenticationPolicy,
        IMailAuthenticationPolicy mailAuthenticationPolicy,
        MailboxStore mailStore,
        bool isTlsUpgradeAvailable,
        MailUpstreamTestCaseReplies? caseReplies)
    {
        ArgumentNullException.ThrowIfNull(authenticationPolicy);
        ArgumentNullException.ThrowIfNull(mailAuthenticationPolicy);
        ArgumentNullException.ThrowIfNull(mailStore);

        this.authenticationPolicy = authenticationPolicy;
        this.mailAuthenticationPolicy = mailAuthenticationPolicy;
        this.mailStore = mailStore;
        this.isTlsUpgradeAvailable = isTlsUpgradeAvailable;
        this.caseReplies = caseReplies;
    }

    /// <summary>
    /// The one scheme answered: <c>smtp</c>.
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["smtp"]);

    /// <summary>
    /// Creates the redactor that masks <c>AUTH</c> initial responses and the answers to
    /// the client lines of a SASL exchange as <c>****</c> in the exchange log, and leaves <c>DATA</c>
    /// content as it arrived (ADR-0183).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A redactor for the connection, used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) => new LineBytesRedactor(new SmtpLineRedactionRule());

    /// <summary>
    /// Sends the greeting, then answers every command line on <paramref name="connection"/>
    /// until the client quits or closes it, a limit is passed, or a fault rule drops it.
    /// </summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        using var reader = new CrlfLineReader(connection, context.Limits, context.TimeProvider, context.GetFirstHeadTimeLeft());
        await new SmtpSession(connection, context, reader, authenticationPolicy, mailAuthenticationPolicy, mailStore, isTlsUpgradeAvailable, caseReplies).RunAsync();
    }

    /// <summary>
    /// Answers a connection past a connection limit: <c>421 4.3.2 surl Too many connections,
    /// closing</c> in place of the greeting, for either <see cref="ConnectionRefusal"/>, then
    /// completes writes (ADR-0053, decision 7).
    /// </summary>
    /// <param name="connection">The connection past the limit.</param>
    /// <param name="refusal">Which limit it is past; both are answered alike.</param>
    /// <param name="cancellationToken">Cancelled when the engine gives up on the refusal.</param>
    /// <returns>A task that completes when the refusal is written and writes are completed.</returns>
    public async ValueTask WriteRefusalAsync(IConnection connection, ConnectionRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await ReplyLineWriter.WriteAsync(connection, SmtpReplies.TooManyConnections, cancellationToken);
        await connection.CompleteWritesAsync(cancellationToken);
    }
}
