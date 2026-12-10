using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Telnet;

/// <summary>
/// The TELNET server (RFC 854, RFC 855): negotiates options, reports what the client tells
/// it about its terminal and environment, then echoes each line back until the client sends
/// <c>quit</c>. A fault rule can hold a line's answer (<c>delay</c>), send the rule's text in
/// place of that answer and close the connection (<c>error</c>), or abort the connection with
/// nothing written for the line (<c>drop</c>).
/// </summary>
/// <remarks>
/// <para>
/// ADR-0025 records how the TELNET server answers, and why.
/// </para>
/// <para>
/// <b>The server speaks first.</b> Upstream curl 8.21.0 sends no negotiation until the server
/// sends one, and sends its standard input as soon as it has it. So on connecting the server
/// sends <c>IAC WILL SUPPRESS-GO-AHEAD</c>, <c>IAC DO TERMINAL-TYPE</c>,
/// <c>IAC DO X-DISPLAY-LOCATION</c>, <c>IAC DO NEW-ENVIRON</c>, <c>IAC DO NAWS</c> and the
/// banner line <c>surl TELNET server: each line is echoed back; quit ends the session.</c>
/// </para>
/// <para>
/// <b>Options.</b> The server performs <c>SUPPRESS-GO-AHEAD</c> and <c>BINARY</c>, and agrees
/// when the client offers either, or <c>TERMINAL-TYPE</c>, <c>X-DISPLAY-LOCATION</c>,
/// <c>NEW-ENVIRON</c> or <c>NAWS</c>, the options upstream curl's <c>-t</c> sets. Every other
/// option is refused, <c>DO</c> with <c>WONT</c> and <c>WILL</c> with <c>DONT</c> (RFC 855),
/// and a request for the state an option is already in is not answered (RFC 1143). Once the
/// client performs <c>TERMINAL-TYPE</c>, <c>X-DISPLAY-LOCATION</c> or <c>NEW-ENVIRON</c> the
/// server sends <c>SEND</c> for it, unless the client has already sent <c>quit</c>. The
/// answer, and the first window size after the client turns <c>NAWS</c> on, is reported as
/// one <see cref="IExchangeLog.Note"/> on the exchange's log. Any other subnegotiation - one
/// not asked for, or a second answer to one <c>SEND</c> - is ignored unreported, so a client
/// cannot flood the log. Other two-byte commands (<c>NOP</c>, <c>AYT</c> and the rest) are
/// ignored.
/// </para>
/// <para>
/// <b>The session.</b> Each line of data, ended by LF (a CR before it dropped) or by CR NUL,
/// is sent back byte for byte, followed by CRLF; a bare CR inside it is sent back as it is.
/// <c>IAC IAC</c> in the client's data is the byte 255, and 255 in an echoed line is sent as
/// <c>IAC IAC</c> (RFC 854). A line reading <c>quit</c>, in any case, is answered
/// <c>bye</c>; the server then closes the connection once the client has answered every
/// <c>SEND</c> it made, echoing nothing more. A client that answers none keeps the
/// connection until the serving engine's idle timeout cancels the exchange (ADR-0006,
/// section 6).
/// </para>
/// <para>
/// <b>Scripted conversation.</b> Built with a <see cref="TelnetScript"/> (ADR-0205), the server sends the script's
/// banner in place of the default one, writes its prompt after the banner and after each answer, answers a line a rule
/// matches with the rule's reply instead of the echo, and records the lines it was sent. <c>quit</c> is never scripted.
/// </para>
/// <para>
/// <b>Fault rules.</b> Each completed line, <c>quit</c> included, first asks the exchange's
/// fault plan (<see cref="TelnetLineFaults"/>; ADR-0124 decision 4, ADR-0138, ADR-0141). A
/// <c>delay</c> rule holds the completed line's answer for its <c>ms</c>, or until the client
/// closes or resets the connection, and the line is then answered as usual. A <c>drop</c> rule
/// aborts the connection, with nothing written for the line. A chosen-error rule's text is sent
/// as one line in place of the line's answer and the connection is closed.
/// </para>
/// <para>
/// <b>Limits.</b> <see cref="ExchangeLimits.MaxLineBytes"/> (ADR-0006, section 1) bounds a
/// line and a subnegotiation. A line longer than it, its line ending included, is answered
/// <c>line too long</c> and the connection closed, a departure from ADR-0006 section 5's
/// close with no bytes that ADR-0025 records. That reply, and the bytes queued ahead of it, are
/// written within <see cref="LimitReplyWriteDeadline"/> or given up on with a note, and the
/// connection is closed either way, never aborted for the limit. A subnegotiation longer than
/// the limit closes the connection with no answer (ADR-0006, section 5). A limit of 0 lets a
/// line or subnegotiation grow without bound. A client that closes the connection ends the
/// session; one that closes it part way through a command gets a note saying so.
/// </para>
/// </remarks>
public sealed class TelnetProtocolServer : IConnectionProtocolServer
{
    /// <summary>
    /// How long the reply to a line that is too long may take to write (ADR-0006, section 5).
    /// </summary>
    public static readonly TimeSpan LimitReplyWriteDeadline = TimeSpan.FromSeconds(1);

    private const int ReadBufferBytes = 4096;

    private readonly TelnetUpstreamTestCaseReplies? upstreamTestCaseReplies;
    private readonly TelnetScript? script;

    /// <summary>
    /// Creates the server as <c>Surl.Composition</c> composes it: banner, CRLF echo and <c>quit</c>.
    /// </summary>
    public TelnetProtocolServer()
    {
    }

    /// <summary>
    /// Creates the server with a test's scripted conversation (ADR-0205): its banner, prompt and line rules. With
    /// nothing scripted it answers exactly as the parameterless one does.
    /// </summary>
    /// <param name="script">The scripted conversation, which a test seeds while the server runs.</param>
    public TelnetProtocolServer(TelnetScript script)
    {
        ArgumentNullException.ThrowIfNull(script);

        this.script = script;
    }

    /// <summary>
    /// Creates the server half of an upstream curl test case: echo-and-close mode
    /// (<see cref="TelnetUpstreamTestCaseReplies"/>). Never composed by the shipped <c>surl</c>.
    /// </summary>
    /// <param name="upstreamTestCaseReplies">The case's idle period and record of what was received.</param>
    public TelnetProtocolServer(TelnetUpstreamTestCaseReplies upstreamTestCaseReplies)
    {
        ArgumentNullException.ThrowIfNull(upstreamTestCaseReplies);

        this.upstreamTestCaseReplies = upstreamTestCaseReplies;
    }

    /// <summary>
    /// The one scheme answered: <c>telnet</c>.
    /// </summary>
    public IReadOnlyList<string> Schemes { get; } = Array.AsReadOnly(["telnet"]);

    /// <summary>
    /// Sends the opening negotiation and banner, then answers everything the client sends
    /// on <paramref name="connection"/> until the session is over or the client closes it.
    /// </summary>
    /// <param name="connection">The accepted connection.</param>
    /// <param name="context">What the server is told about this exchange.</param>
    /// <returns>A task that completes when the exchange is over.</returns>
    public async Task ServeAsync(IConnection connection, ExchangeContext context)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(context);

        var cancellationToken = context.CancellationToken;
        var session = new TelnetSession(context.Log, context.Limits.MaxLineBytes, upstreamTestCaseReplies is not null, script);
        var buffer = new byte[ReadBufferBytes];

        await WriteOutboundAsync(connection, session, cancellationToken);
        while (!session.IsOver)
        {
            var read = await ReadAsync(connection, buffer, context);
            if (read is null or 0)
            {
                session.ReceiveClose();

                return;
            }

            upstreamTestCaseReplies?.Record(buffer.AsSpan(0, read.Value));
            await ReceiveAsync(connection, session, buffer.AsMemory(0, read.Value), context);
            await WriteAnswersAsync(connection, session, context);
        }
    }

    // Writes what a read was answered: within the limit's write deadline when it ends in
    // "line too long", on the exchange's token alone otherwise.
    private static Task WriteAnswersAsync(IConnection connection, TelnetSession session, ExchangeContext context) =>
        session.IsClosingForLineTooLong
            ? WriteLineTooLongReplyAsync(connection, session, context)
            : WriteOutboundAsync(connection, session, context.CancellationToken);

    // The reply, and the bytes queued ahead of it, get one second from the violation to be
    // written; a client that does not read them in time is closed all the same, never aborted
    // (ADR-0006, section 5 and amendment 3).
    private static async Task WriteLineTooLongReplyAsync(IConnection connection, TelnetSession session, ExchangeContext context)
    {
        using var deadline = new CancellationTokenSource(LimitReplyWriteDeadline, context.TimeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, deadline.Token);
        try
        {
            await WriteOutboundAsync(connection, session, either.Token);
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note("The line too long reply was not written within the one-second write deadline; the connection was closed.");
        }
    }

    // Reads once; in echo-and-close mode, once the client has sent something, gives up after the
    // case's idle period and returns null so the connection closes.
    private async Task<int?> ReadAsync(IConnection connection, byte[] buffer, ExchangeContext context)
    {
        var cancellationToken = context.CancellationToken;
        if (upstreamTestCaseReplies is not { HasReceivedAnything: true })
        {
            return await connection.ReadAsync(buffer, cancellationToken);
        }

        using var idle = new CancellationTokenSource(upstreamTestCaseReplies.IdlePeriod, context.TimeProvider);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, idle.Token);
        try
        {
            return await connection.ReadAsync(buffer, either.Token);
        }
        catch (OperationCanceledException) when (idle.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // Hands the session what was read, asking the fault plan about each line it completes before
    // the line is answered; stops once the session is over.
    // What earlier lines of the read were answered is written before the plan is asked, so a delay
    // holds only this line's answer and a drop leaves those answers sent.
    private static async Task ReceiveAsync(IConnection connection, TelnetSession session, ReadOnlyMemory<byte> bytes, ExchangeContext context)
    {
        while (!bytes.IsEmpty && !session.IsOver)
        {
            bytes = bytes[session.Receive(bytes.Span)..];
            if (session.LineAwaitingAnswer is not null)
            {
                await WriteOutboundAsync(connection, session, context.CancellationToken);
                var rule = await TelnetLineFaults.FindAndApplyAsync(context, connection, session.CompletedLineCount);
                if (rule is { Kind: FaultKind.Drop })
                {
                    session.EndWithoutAnswer();
                }
                else
                {
                    session.AnswerAwaitingLine(rule?.Reply);
                }
            }
        }
    }

    private static async Task WriteOutboundAsync(IConnection connection, TelnetSession session, CancellationToken cancellationToken)
    {
        var outbound = session.TakeOutbound();
        if (outbound.Length > 0)
        {
            await connection.WriteAsync(outbound, cancellationToken);
        }
    }
}
