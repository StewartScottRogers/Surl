using System.Runtime.ExceptionServices;
using System.Text;
using Surl.Content;
using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Ftp;

/// <summary>
/// The FTP server's control connection (RFC 959): greets the client, logs it in with
/// <c>USER</c> and <c>PASS</c> through the authentication policy, and answers its command
/// lines one after another until it sends <c>QUIT</c> or closes the connection. ADR-0052
/// records the answers.
/// </summary>
/// <remarks>
/// <para>
/// <b>The greeting</b> is <c>220 surl FTP server ready</c>, with no version (ADR-0006, section
/// 3), sent as soon as the connection is served.
/// </para>
/// <para>
/// <b>Logins.</b> Every login goes to <see cref="IAuthenticationPolicy.CheckPasswordLoginAsync"/>
/// with the listen URL's scheme, the name and password as sent and the connection's TLS session,
/// and only the policy decides; a checked login is noted as <see cref="CheckedLogin"/> says
/// (ADR-0032; ADR-0038; ADR-0052, decision 3). Until a login is accepted only <c>USER</c>,
/// <c>PASS</c>, <c>AUTH</c>, <c>PBSZ</c>, <c>PROT</c>, <c>FEAT</c>, <c>SYST</c>, <c>HELP</c>,
/// <c>NOOP</c>, <c>OPTS</c> and <c>QUIT</c> are answered; everything else is <c>530 Please log
/// in with USER and PASS</c>.
/// </para>
/// <para>
/// <b>Commands answered.</b> <c>USER</c>, <c>PASS</c>, <c>PWD</c>/<c>XPWD</c>,
/// <c>CWD</c>/<c>XCWD</c> (through the content store, so a hidden directory and <c>/.surl</c>
/// are missing), <c>CDUP</c>/<c>XCUP</c>, <c>TYPE</c>, <c>MODE</c>, <c>STRU</c>, <c>SYST</c>,
/// <c>FEAT</c>, <c>OPTS UTF8 ON</c>, <c>NOOP</c>, <c>HELP</c>, <c>ALLO</c>, <c>ACCT</c> and
/// <c>QUIT</c>; and for downloads <c>EPSV</c>, <c>PASV</c>, <c>EPRT</c>, <c>PORT</c>,
/// <c>SIZE</c>, <c>MDTM</c>, <c>REST</c>, <c>RETR</c> and <c>ABOR</c> (ADR-0052, decisions 4
/// and 6); and for listings <c>LIST</c>, <c>NLST</c>, <c>MLSD</c> and <c>MLST</c> (decision 7).
/// And for uploads and file management <c>STOR</c>, <c>APPE</c>, <c>MKD</c>, <c>RMD</c>,
/// <c>DELE</c>, <c>RNFR</c>, <c>RNTO</c> and <c>SITE</c> (decision 8). Every other command is
/// <c>502 Command not implemented</c>.
/// </para>
/// <para>
/// <b>TLS</b> (ADR-0052, decision 5). On <c>ftp://</c>, <c>AUTH TLS</c> or <c>AUTH SSL</c> is
/// answered <c>234</c>, every byte pipelined after the <c>AUTH</c> line is thrown away unrun,
/// and the control connection is upgraded with <see cref="IConnection.UpgradeToTlsAsync"/> -
/// only when a TLS upgrade is available, which in <c>surl</c> means a certificate or TLS-SRP
/// (<c>ServerTlsComposition.IsTlsUpgradeAvailable</c>; ADR-0122, decision 5); only when none is
/// available is it <c>534 TLS is not available</c>, and a login the policy wants over TLS then
/// stays refused as plain text. <c>PBSZ</c> needs TLS,
/// <c>PROT</c> needs <c>PBSZ</c>, and after <c>PROT P</c> each data connection is upgraded to
/// TLS after its <c>150</c>; <c>CCC</c> is refused, so the control connection stays
/// encrypted. <c>ftps://</c> is TLS from the first byte - the engine's handshake - and its
/// data connections are TLS until a <c>PROT C</c>.
/// </para>
/// <para>
/// <b>Listings.</b> <c>LIST</c>, <c>NLST</c> and <c>MLSD</c> of a directory are sent over a
/// data connection only when the content store lists directories (<c>--list-directories</c>);
/// otherwise each is <c>550 No such directory</c>, exactly as for a missing one, before any
/// data connection is used. The content store leaves out <c>/.surl</c> and, unless
/// <c>--serve-dot-files</c>, dot-files. <c>LIST</c> and <c>NLST</c> naming one file, and
/// <c>MLST</c> of any exposed entry, are not directory listings and are answered either way.
/// </para>
/// <para>
/// <b>Data connections.</b> The server never opens a socket: <c>EPSV</c> and <c>PASV</c> ask
/// <see cref="ExchangeContext.DataConnections"/> for a passive listener on the control
/// connection's address that accepts only from its peer, and <c>EPRT</c> and <c>PORT</c> are
/// accepted only for the peer's own address at a port of 1024 or above, and dialled through it
/// when the transfer starts. <c>RETR</c> refuses a missing, hidden or unreadable file with
/// <c>550</c> and a <c>REST</c> offset past the end with <c>554</c> before any data connection
/// is opened, answers <c>425</c> when none can be, and otherwise sends <c>150</c>, the file
/// from the offset, and <c>226</c> - or <c>426</c> when curl closes the data connection early,
/// or <c>451</c> when the file fails to read part way, resetting the data connection either way.
/// A listing whose data connection the client closes early is <c>426</c> and a reset too. A
/// transfer that succeeds closes its data connection without a reset.
/// </para>
/// <para>
/// <b>Uploads.</b> A <c>STOR</c> or <c>APPE</c> whose data connection fails before the whole
/// upload arrived is <c>426</c>, and one the file system fails is <c>451</c>; either resets the
/// data connection, if one is open.
/// </para>
/// <para>
/// <b>Uploads past a limit.</b> An upload past <c>--max-filesize</c>, or refused by an
/// <c>out-of-space</c> fault rule, has its data connection closed, never reset, and is then
/// answered <c>552</c> (ADR-0052, Amendment 1); one refused before a data connection was open
/// opens it first, and is answered <c>425</c> instead when it cannot be opened or its TLS
/// handshake fails or is not complete within the head timeout. The <c>552</c> is written within
/// <see cref="LimitReplyWriteDeadline"/>,
/// started when its write starts and linked to <see cref="ExchangeContext.ShutdownToken"/>, as
/// the <c>500</c> and the two <c>421</c> replies to a late line and a cancelled exchange are;
/// unlike them it leaves writes open, and once written the control connection stays open for the
/// next command. One not written in time ends the exchange, the control connection closed
/// without a reset.
/// </para>
/// <para>
/// <b>Limits.</b> A command line longer than <see cref="ExchangeLimits.MaxLineBytes"/>, its line
/// ending included, is answered <c>500 Command line too long</c> and the connection is closed
/// without reading the rest. A command line not complete within
/// <see cref="ExchangeLimits.HeadTimeout"/> is answered <c>421 Timeout waiting for a
/// command</c> and the connection is closed. The first line's clock starts when the connection
/// is served and has only the time <see cref="ExchangeContext.GetFirstHeadTimeLeft"/> then
/// gives: the head timeout less what has passed since
/// <see cref="ExchangeContext.FirstHeadClockStartTimestamp"/>, an <c>ftps://</c> handshake
/// included, or all of it when that is not set (ADR-0006, Amendment 6). Every later line has a
/// whole head timeout from its first byte. Each TLS handshake the server asks for - after
/// <c>AUTH TLS</c> or <c>AUTH SSL</c>, and on a protected data connection - has one whole head
/// timeout of its own, from the call that starts it. Past it, the one after <c>AUTH</c> ends the
/// exchange with nothing written after <c>234</c> and no reset, and a data connection's closes
/// that connection without a reset and answers <c>425</c>, the control connection staying open.
/// When the engine cancels the exchange -
/// its idle timeout or maximum duration, as <see cref="ExchangeContext.IsCancelledForALimit"/>
/// says - the server stops, closes any data connection and answers <c>421 Timeout, closing</c>;
/// during a data connection's handshake that <c>421</c> goes on the control connection and
/// nothing is written on the data connection. During the handshake after <c>AUTH</c> there is no
/// <c>421</c>: a cancelled upgrade leaves a connection that cannot be written on, so the server
/// notes it and ends the exchange with nothing written after <c>234</c> and no reset (ADR-0006,
/// Amendment 8). When the engine cancels the exchange at shutdown, the server stops with no
/// farewell and the cancellation propagates (ADR-0059). The <c>500</c> and the two <c>421</c>
/// replies to a late line and a cancelled exchange are each written within
/// <see cref="LimitReplyWriteDeadline"/>, on that deadline linked to
/// <see cref="ExchangeContext.ShutdownToken"/>, then writes are completed; shutdown cuts one off. A connection past a
/// connection limit is answered <c>421 Too many connections</c> by
/// <see cref="WriteRefusalAsync"/> (ADR-0006, section 5; ADR-0052, decision 10). A client that
/// closes the connection part way through a line gets no reply.
/// </para>
/// </remarks>
public sealed class FtpProtocolServer : IConnectionProtocolServer, IConnectionRefusalWriter, IExchangeBytesRedactingServer
{
    /// <summary>
    /// How long the reply to a limit may take to write (ADR-0006, section 5): to a line that is
    /// too long or late, to an exchange cancelled for a limit, and the <c>552</c> to an upload
    /// refused as too large (ADR-0052, Amendment 1).
    /// </summary>
    public static readonly TimeSpan LimitReplyWriteDeadline = TimeSpan.FromSeconds(1);

    private const string Greeting = "220 surl FTP server ready\r\n";
    private const string RefusalReply = "421 Too many connections\r\n";
    private const string HeadTimedOutReply = "421 Timeout waiting for a command\r\n";
    private const string LineTooLongReply = "500 Command line too long\r\n";
    private const string ExchangeCancelledReply = "421 Timeout, closing\r\n";

    private readonly ContentStore contentStore;
    private readonly IAuthenticationPolicy authenticationPolicy;
    private readonly bool isTlsUpgradeAvailable;
    private readonly FtpUpstreamTestCaseReplies? upstreamTestCaseReplies;

    /// <summary>
    /// Creates an FTP server over <paramref name="contentStore"/> whose logins
    /// <paramref name="authenticationPolicy"/> judges.
    /// </summary>
    /// <param name="contentStore">The content store the server's paths name.</param>
    /// <param name="authenticationPolicy">Who may log in.</param>
    /// <param name="isTlsUpgradeAvailable">
    /// Whether a TLS upgrade is available - in <c>surl</c>, a certificate (<c>--cert</c> or
    /// <c>--self-signed</c>) or TLS-SRP (<c>ServerTlsComposition.IsTlsUpgradeAvailable</c>;
    /// ADR-0122, decision 5) - so <c>AUTH TLS</c> can upgrade the control connection and
    /// <c>FEAT</c> lists it; only when none is available is <c>AUTH TLS</c>
    /// <c>534 TLS is not available</c> (ADR-0032, section 10).
    /// </param>
    public FtpProtocolServer(ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool isTlsUpgradeAvailable = false)
        : this(contentStore, authenticationPolicy, isTlsUpgradeAvailable, upstreamTestCaseReplies: null)
    {
    }

    /// <summary>
    /// Creates the server, playing an upstream test case's reply when
    /// <paramref name="upstreamTestCaseReplies"/> is given (<see cref="FtpUpstreamTestCaseServer"/>).
    /// </summary>
    internal FtpProtocolServer(
        ContentStore contentStore, IAuthenticationPolicy authenticationPolicy, bool isTlsUpgradeAvailable, FtpUpstreamTestCaseReplies? upstreamTestCaseReplies)
    {
        ArgumentNullException.ThrowIfNull(contentStore);
        ArgumentNullException.ThrowIfNull(authenticationPolicy);

        this.contentStore = contentStore;
        this.authenticationPolicy = authenticationPolicy;
        this.isTlsUpgradeAvailable = isTlsUpgradeAvailable;
        this.upstreamTestCaseReplies = upstreamTestCaseReplies;
    }

    /// <summary>
    /// The schemes answered: <c>ftp</c>, and <c>ftps</c>, whose TLS handshake the engine
    /// completes before <see cref="ServeAsync"/>.
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["ftp", "ftps"]);

    /// <summary>
    /// Creates the redactor that writes the argument of <c>PASS</c> and <c>ACCT</c> as <c>****</c>
    /// in the exchange log (ADR-0182, decision 6).
    /// </summary>
    /// <param name="context">The exchange the redactor is for.</param>
    /// <returns>A line redactor for the control connection, used by that exchange alone.</returns>
    public IReceivedBytesRedactor CreateRedactor(ExchangeRedactionContext context) =>
        new LineBytesRedactor(new FtpLineRedactionRule(), endsLineAtBareLineFeed: true);

    /// <summary>
    /// Sends the greeting, then answers every command line on <paramref name="connection"/>
    /// until the client quits or closes it, a line is too long or late, the handshake after
    /// <c>AUTH</c> is not complete within the head timeout or is cancelled for a limit, a
    /// <c>552</c> is not written within its deadline, a <c>drop</c> fault rule aborts it, or the
    /// exchange is cancelled.
    /// </summary>
    /// <param name="connection">The accepted control connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        using var reader = new FtpLineReader(connection, context.Limits.MaxLineBytes, context.Limits.HeadTimeout, context.TimeProvider);
        reader.StartHeadTimeout(context.GetFirstHeadTimeLeft());

        await connection.WriteAsync(GreetingBytes(), context.CancellationToken);

        var responder = new FtpCommandResponder(connection, context, reader, contentStore, authenticationPolicy, isTlsUpgradeAvailable, upstreamTestCaseReplies);
        var failure = await CaptureFailureAsync(() => AnswerEveryLineAsync(connection, context, reader, responder));
        await responder.DisposeAsync();

        if (failure?.SourceException is OperationCanceledException && context.IsCancelledForALimit)
        {
            context.Log.Note("The exchange was cancelled; answered 421 and closed.");
            await WriteLimitReplyAsync(connection, context, ExchangeCancelledReply);
            return;
        }

        failure?.Throw();
    }

    /// <summary>
    /// Answers a connection past a connection limit: <c>421 Too many connections</c> for either
    /// <see cref="ConnectionRefusal"/>, in place of the greeting, then completes writes
    /// (ADR-0052, decision 10).
    /// </summary>
    /// <param name="connection">The connection past the limit.</param>
    /// <param name="refusal">Which limit it is past; both are answered alike.</param>
    /// <param name="cancellationToken">Cancelled when the engine gives up on the refusal.</param>
    /// <returns>A task that completes when the refusal is written and writes are completed.</returns>
    public async ValueTask WriteRefusalAsync(IConnection connection, ConnectionRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await WriteAsync(connection, RefusalReply, cancellationToken);
        await connection.CompleteWritesAsync(cancellationToken);
    }

    // An upstream test case's REPLY welcome replaces the greeting.
    private byte[] GreetingBytes() =>
        upstreamTestCaseReplies?.TakeScriptedReply(FtpUpstreamTestCaseServerCommands.WelcomeCommand) ?? Encoding.ASCII.GetBytes(Greeting);

    // Runs work and hands back what it threw instead of throwing it, so the caller disposes the
    // responder - and with it any passive listener still waiting - with an await outside any
    // catch or finally block.
    private static async Task<ExceptionDispatchInfo?> CaptureFailureAsync(Func<Task> work)
    {
        try
        {
            await work();
            return null;
        }
        catch (Exception exception)
        {
            return ExceptionDispatchInfo.Capture(exception);
        }
    }

    private static async Task AnswerEveryLineAsync(
        IConnection connection, ExchangeContext context, FtpLineReader reader, FtpCommandResponder responder)
    {
        var keepsConnectionOpen = true;
        while (keepsConnectionOpen)
        {
            var result = await reader.ReadLineAsync(context.CancellationToken);
            keepsConnectionOpen = result.Line is { } line
                ? await responder.AnswerAsync(line)
                : await AnswerNoLineAsync(connection, context, result.Outcome);
        }
    }

    private static async Task<bool> AnswerNoLineAsync(IConnection connection, ExchangeContext context, FtpLineReadOutcome outcome)
    {
        switch (outcome)
        {
            case FtpLineReadOutcome.LineTooLong:
                context.Log.Note($"A command line was longer than {context.Limits.MaxLineBytes} bytes; answered 500 and closed.");
                await WriteLimitReplyAsync(connection, context, LineTooLongReply);
                break;
            case FtpLineReadOutcome.HeadTimedOut:
                context.Log.Note("A command line was not complete within the head timeout; answered 421 and closed.");
                await WriteLimitReplyAsync(connection, context, HeadTimedOutReply);
                break;
            case FtpLineReadOutcome.ConnectionClosedMidLine:
                context.Log.Note("The client closed the connection part way through a command line.");
                break;
        }

        return false;
    }

    /// <summary>
    /// Runs <paramref name="writeAsync"/>, the write of a reply to a limit, under
    /// <see cref="LimitReplyWriteDeadline"/> (ADR-0006, section 5). Past the deadline it notes
    /// that in the exchange log and answers <see langword="false"/>: the caller then ends the
    /// exchange, so the connection is closed without being aborted.
    /// </summary>
    /// <remarks>
    /// The deadline is linked to shutdown, never to the exchange's token: the reply to a limit's
    /// cancellation is written after that token is cancelled, and a reply already being written
    /// when the exchange is cancelled for a limit still gets its second; shutdown cuts it off
    /// (ADR-0059).
    /// </remarks>
    /// <param name="context">The exchange: its clock, shutdown token and log.</param>
    /// <param name="writeAsync">Writes the reply, on the token it is given.</param>
    /// <returns>Whether the reply was written within the deadline.</returns>
    /// <exception cref="OperationCanceledException">Shutdown cut the write off.</exception>
    internal static async Task<bool> TryWriteWithinLimitReplyDeadlineAsync(
        ExchangeContext context, Func<CancellationToken, ValueTask> writeAsync)
    {
        using var deadline = new CancellationTokenSource(LimitReplyWriteDeadline, context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.ShutdownToken, deadline.Token);
        try
        {
            await writeAsync(cancellation.Token);
            return true;
        }
        catch (OperationCanceledException) when (!context.ShutdownToken.IsCancellationRequested)
        {
            context.Log.Note("The reply was not written within the one-second write deadline; the connection was closed.");
            return false;
        }
    }

    /// <summary>
    /// Upgrades <paramref name="connection"/> to TLS, giving the handshake one whole
    /// <see cref="ExchangeLimits.HeadTimeout"/> of its own, from this call (ADR-0006, Amendment
    /// 6, decision 4). It writes nothing, notes nothing and never aborts the connection.
    /// </summary>
    /// <param name="connection">The control connection after <c>234</c>, or a protected data connection.</param>
    /// <param name="context">The exchange: its head timeout, clock and cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when the handshake completed; <see langword="false"/> when it was
    /// not complete within the head timeout.
    /// </returns>
    /// <exception cref="OperationCanceledException">The exchange was cancelled.</exception>
    /// <exception cref="TlsHandshakeException">The handshake failed.</exception>
    /// <exception cref="IOException">The connection was aborted, reset or failed.</exception>
    internal static async Task<bool> TryUpgradeToTlsWithinHeadTimeoutAsync(IConnection connection, ExchangeContext context)
    {
        using var headTimeout = new CancellationTokenSource(context.Limits.HeadTimeout, context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, headTimeout.Token);
        try
        {
            await connection.UpgradeToTlsAsync(cancellation.Token);
            return true;
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    // A limit's reply that ends the exchange: written, then writes completed, both within the
    // one deadline.
    private static Task WriteLimitReplyAsync(IConnection connection, ExchangeContext context, string reply) =>
        TryWriteWithinLimitReplyDeadlineAsync(context, async cancellationToken =>
        {
            await WriteAsync(connection, reply, cancellationToken);
            await connection.CompleteWritesAsync(cancellationToken);
        });

    private static ValueTask WriteAsync(IConnection connection, string text, CancellationToken cancellationToken) =>
        connection.WriteAsync(Encoding.ASCII.GetBytes(text), cancellationToken);
}
