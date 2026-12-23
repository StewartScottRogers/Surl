using System.Text;
using System.Xml.Linq;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Xmpp;

/// <summary>
/// One XMPP connection (ADR-0114 decisions 1 to 4, 6 and 7): the client's first stream header
/// within what the first head clock has left (<see cref="ExchangeContext.GetFirstHeadTimeLeft"/>,
/// ADR-0006 amendment 6), the response header and the features of the connection's phase, then
/// first-level elements until the client closes the stream, the input ends, or a stream error ends
/// it. After <c>&lt;starttls/&gt;</c> upgrades the connection, and after SASL success, the client
/// opens a new stream on the same connection, whose header has a whole head timeout. No resource
/// bound within what the first head clock had left when the connection was taken, plus a head
/// timeout, is <c>policy-violation</c>.
/// </summary>
internal sealed class XmppServerConnection
{
    /// <summary>
    /// How long after the violation, or the exchange's cancellation, the server gives up on the
    /// stream error that closes a stream and on completing its writes (ADR-0006 section 5 and
    /// amendment 3).
    /// </summary>
    public static readonly TimeSpan ClosingErrorWriteDeadline = TimeSpan.FromSeconds(1);

    /// <summary>The SASL mechanisms an XMPP stream may offer, in the order it offers them (ADR-0114 decision 3).</summary>
    private static readonly string[] OfferableMechanisms = ["SCRAM-SHA-256", "SCRAM-SHA-1", "PLAIN"];

    private const string AnonymousMechanism = "ANONYMOUS";

    private static readonly XName StartTls = XNamespace.Get(XmppNamespaces.Tls) + "starttls";

    private static readonly XName Auth = XNamespace.Get(XmppNamespaces.Sasl) + "auth";

    private static readonly XName Response = XNamespace.Get(XmppNamespaces.Sasl) + "response";

    private static readonly XName Abort = XNamespace.Get(XmppNamespaces.Sasl) + "abort";

    /// <summary>The most bytes of routed stanzas one stream may hold unsent before it ends with policy-violation (ADR-0114 decision 7).</summary>
    public const long MaxUnsentRoutedBytes = 16L * 1024 * 1024;

    private readonly IConnection connection;
    private readonly ExchangeContext context;
    private readonly XmppServerOptions options;
    private readonly IReadOnlyList<string> domains;
    private readonly XmppSaslLogin login;
    private readonly XmppSessionRegistry sessions;
    private readonly Lock writeOrder = new();
    private Task lastWrite = Task.CompletedTask;
    private XmppStreamReader reader;
    private XmppResourceBinding? binding;
    private readonly CancellationTokenSource endRequest = new();
    private readonly CancellationTokenSource readCancellation;
    private readonly CancellationTokenSource loginDeadline;

    // Cancelled ClosingErrorWriteDeadline after StartClosingDeadline; every write ends with it.
    // Never disposed, like endRequest: another stream may ask this one to end after it was served.
    private readonly CancellationTokenSource closingDeadline;
    private bool closingDeadlineStarted;
    private string? endCondition;
    private XmppBoundSession? session;
    private XmppStanzaRouter? router;
    private string[] offeredMechanisms = [];
    private string streamDomain = string.Empty;
    private bool headerSent;
    private bool connectionUnusable;
    private long unsentRoutedBytes;

    public XmppServerConnection(IConnection connection, ExchangeContext context, XmppServerOptions options, XmppSessionRegistry sessions)
    {
        this.connection = connection;
        this.context = context;
        this.options = options;
        this.sessions = sessions;
        reader = new XmppStreamReader(connection, context.Limits.MaxMessageBytes);
        domains = XmppDomains.Served(context.ListenUrl, context.LocalEndPoint, options.MailDomains);
        login = new XmppSaslLogin(options.AuthenticationPolicy, context, options.RandomSource, WriteAsync);
        readCancellation = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, endRequest.Token);
        closingDeadline = new CancellationTokenSource(Timeout.InfiniteTimeSpan, context.TimeProvider);

        // Decision 7 and ADR-0006 amendment 6: no resource bound within twice the head timeout of the
        // first head clock's start (of now, when the exchange has none) is policy-violation.
        var headTimeout = context.Limits.HeadTimeout;
        loginDeadline = new CancellationTokenSource(
            headTimeout == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan : context.GetFirstHeadTimeLeft() + headTimeout,
            context.TimeProvider);
        loginDeadline.Token.Register(() => RequestEnd(XmppStreamErrors.PolicyViolation));
    }

    private enum ElementOutcome
    {
        Continue,
        RestartAfterTls,
        RestartAfterLogin,
        EndStream,
    }

    // Decision 2: before TLS, when a TLS upgrade is available (a certificate or TLS-SRP), unless --allow-plaintext-auth.
    private bool IsTlsRequired =>
        connection.TlsSession is null && options.IsTlsUpgradeAvailable && !options.AllowPlaintextAuthentication;

    public async Task ServeAsync()
    {
        try
        {
            await ServeUntilClosedAsync();
        }
        finally
        {
            if (session is not null)
            {
                sessions.Remove(session);
            }

            loginDeadline.Dispose();
            readCancellation.Dispose();
        }
    }

    // Another stream took over this one's resource (conflict), or the login deadline passed
    // (policy-violation): the closing deadline starts, the read in progress is cut off and the
    // error written.
    private void RequestEnd(string condition)
    {
        endCondition = condition;
        StartClosingDeadline();
        endRequest.Cancel();
    }

    // Starts at the first violation only, so a later one never gives the close more time.
    private void StartClosingDeadline()
    {
        if (!Interlocked.Exchange(ref closingDeadlineStarted, true))
        {
            closingDeadline.CancelAfter(ClosingErrorWriteDeadline);
        }
    }

    private async Task ServeUntilClosedAsync()
    {
        try
        {
            await ServeStreamsAsync();
            if (!connectionUnusable)
            {
                await connection.CompleteWritesAsync(context.CancellationToken);
            }
        }
        catch (XmppStreamErrorException error)
        {
            context.Log.Note($"{error.Message}; answered the stream error {error.Condition} and closed.");
            await CloseWithErrorAsync(error.Condition, context.CancellationToken);
        }
        catch (OperationCanceledException) when (context.CancellationToken.IsCancellationRequested)
        {
            await SayFarewellAsync();
        }
        catch (OperationCanceledException) when (endCondition is not null)
        {
            context.Log.Note($"The stream was ended; answered the stream error {endCondition} and closed.");
            await CloseWithErrorAsync(endCondition, context.CancellationToken);
        }
        catch (IOException failure)
        {
            context.Log.Note($"The connection failed ({failure.Message}).");
        }
    }

    // Each stream after the first is the one the client opens after TLS (RFC 6120 5.4.3.3) or
    // after SASL success (6.4.6).
    private async Task ServeStreamsAsync()
    {
        var header = await ReadHeaderWithinHeadTimeoutAsync(context.GetFirstHeadTimeLeft(), upgradeFirst: false);
        while (header is not null)
        {
            header = await ServeStreamAsync(header);
        }
    }

    // One stream: its header answered, then its elements; returns the next stream's header when
    // the connection was upgraded or logged in and the client opened one, else null. A whole head
    // timeout runs from <proceed/> or <success/> to the new header (decision 7).
    private async Task<XmppStreamHeader?> ServeStreamAsync(XmppStreamHeader header)
    {
        await OpenStreamAsync(header);
        if (header.IsEmptyElement)
        {
            await WriteAsync(XmppStreamText.Close);
            return null;
        }

        while (await reader.ReadElementAsync(readCancellation.Token) is { } element)
        {
            var outcome = await AnswerAsync(element);
            if (outcome != ElementOutcome.Continue)
            {
                return outcome == ElementOutcome.EndStream
                    ? null
                    : await ReadHeaderWithinHeadTimeoutAsync(context.Limits.HeadTimeout, upgradeFirst: outcome == ElementOutcome.RestartAfterTls);
            }
        }

        if (reader.ClientClosedStream)
        {
            context.Log.Note("The client closed the stream; closed.");
            await WriteAsync(XmppStreamText.Close);
        }

        return null;
    }

    // Decision 7: a complete stream header within timeAllowed, the TLS handshake included when
    // upgradeFirst. For the first header that is what the first head clock has left (ADR-0006
    // amendment 6); from <proceed/> or <success/> it is a whole head timeout.
    private async Task<XmppStreamHeader?> ReadHeaderWithinHeadTimeoutAsync(TimeSpan timeAllowed, bool upgradeFirst)
    {
        using var headTimeout = new CancellationTokenSource(timeAllowed, context.TimeProvider);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(readCancellation.Token, headTimeout.Token);
        if (upgradeFirst && !await UpgradedToTlsAsync(cancellation.Token))
        {
            return null;
        }

        try
        {
            return await reader.ReadHeaderAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (endCondition is null && !context.CancellationToken.IsCancellationRequested)
        {
            throw new XmppStreamErrorException(XmppStreamErrors.ConnectionTimeout, "No stream header arrived within the head timeout");
        }
    }

    // RFC 6120 5.4.3.2: a handshake that fails, or is cut off, leaves no TLS to write in, so the
    // connection closes with no bytes. After it a new XML parser reads the new stream, and any
    // byte the old one had buffered past <starttls/> is thrown away (5.4.3.3).
    private async Task<bool> UpgradedToTlsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var session = await connection.UpgradeToTlsAsync(cancellationToken);
            context.Log.Note($"Upgraded to {session.Protocol}.");
            reader = new XmppStreamReader(connection, context.Limits.MaxMessageBytes);
            return true;
        }
        catch (TlsHandshakeException failure)
        {
            connectionUnusable = true;
            context.Log.Note($"The TLS handshake failed ({failure.OperatorReason}); closed.");
            return false;
        }
        catch (OperationCanceledException)
        {
            connectionUnusable = true;
            context.Log.Note("The TLS handshake did not finish; closed.");
            return false;
        }
    }

    // Decision 1: the domain, then the version, then the response header and features.
    private async Task OpenStreamAsync(XmppStreamHeader header)
    {
        var domain = StreamDomain(header.To);
        RequireVersion1(header.Version);
        streamDomain = domain;
        var language = string.IsNullOrEmpty(header.Language) ? XmppStreamText.DefaultLanguage : header.Language;
        await WriteHeaderAsync(domain, language);
        await WriteAsync(Features());
        context.Log.Note($"Opened a stream for {domain}.");
    }

    // Decision 2's table: the bind feature alone once logged in; STARTTLS alone while it is
    // required; otherwise voluntary STARTTLS while the connection could still be upgraded, then
    // the SASL mechanisms for the TLS state.
    private string Features()
    {
        if (binding is not null)
        {
            return XmppStreamText.Features(XmppSaslText.BindFeature);
        }

        if (IsTlsRequired)
        {
            return XmppStreamText.Features(XmppStreamText.StartTlsRequired);
        }

        var startTls = connection.TlsSession is null && options.IsTlsUpgradeAvailable ? XmppStreamText.StartTlsOffered : string.Empty;
        var offered = options.AuthenticationPolicy.GetSaslMechanisms(new SaslOfferRequest(context.Scheme, connection.TlsSession));
        offeredMechanisms = [.. OfferableMechanisms.Where(offered.Contains), .. options.OffersAnonymous ? (string[])[AnonymousMechanism] : []];
        return XmppStreamText.Features(startTls + XmppStreamText.Mechanisms(offeredMechanisms));
    }

    // Once logged in, stanzas go to the binding. Before: <starttls/> is served, and SASL's
    // elements (decision 3), except that while TLS is required <auth/> is refused and the stream
    // kept (decision 2). Anything else ends the stream.
    private async Task<ElementOutcome> AnswerAsync(XElement element)
    {
        if (binding is not null)
        {
            await AnswerStanzaAsync(binding, RequireStanza(element));
            return ElementOutcome.Continue;
        }

        if (element.Name == StartTls)
        {
            return await AnswerStartTlsAsync();
        }

        if (element.Name == Auth && IsTlsRequired)
        {
            await login.RefuseBeforeTlsAsync();
            return ElementOutcome.Continue;
        }

        return IsTlsRequired ? throw Refusal(element) : await AnswerSaslAsync(element);
    }

    // Decision 4, then 5: the binding until a resource is bound, then the router, with the stream
    // in the server's registry so other streams can reach it.
    private async Task AnswerStanzaAsync(XmppResourceBinding resourceBinding, XElement stanza)
    {
        if (router is not null)
        {
            await router.AnswerAsync(stanza);
            return;
        }

        await resourceBinding.AnswerAsync(stanza);
        if (session is not null)
        {
            router = new XmppStanzaRouter(session, sessions, domains, context, WriteAsync, connection);
        }
    }

    // Decision 4: the stream joins the registry before its bind result is written, taking over a
    // stream bound to the same resource (conflict) unless the account is at its resource cap.
    private bool TryBind(string resource)
    {
        var candidate = new XmppBoundSession(login.BareJid!, resource, Deliver, RequestEnd);
        if (!sessions.TryAdd(candidate, out var displaced))
        {
            return false;
        }

        session = candidate;
        loginDeadline.Dispose();
        displaced?.EndWithError(XmppStreamErrors.Conflict);
        return true;
    }

    // A stanza another stream routes here is queued behind this stream's other writes and counts as
    // delivered at once, so a slow reader never holds up the sender. More than MaxUnsentRoutedBytes
    // queued and not yet taken by the transport ends this stream with policy-violation (ADR-0114
    // decision 7); the stanza that crossed the limit is dropped and the sender is not told.
    private void Deliver(string stanza)
    {
        var size = Encoding.UTF8.GetByteCount(stanza);
        if (Interlocked.Add(ref unsentRoutedBytes, size) > MaxUnsentRoutedBytes)
        {
            Interlocked.Add(ref unsentRoutedBytes, -size);
            RequestEnd(XmppStreamErrors.PolicyViolation);
            return;
        }

        _ = WriteRoutedAsync(stanza, size);
    }

    // A failed or cancelled write is not the sender's to know about: this stream finds its
    // connection broken on its own next read or write.
    private async Task WriteRoutedAsync(string stanza, int size)
    {
        try
        {
            await WriteAsync(stanza, context.CancellationToken);
        }
        catch (Exception failure) when (failure is IOException or OperationCanceledException)
        {
            context.Log.Note($"A routed stanza could not be written ({failure.Message}).");
        }
        finally
        {
            Interlocked.Add(ref unsentRoutedBytes, -size);
        }
    }
    // RFC 6120 6.4: each SASL element to the login; on success the binding takes over and a new
    // XML parser reads the stream the client restarts (6.4.6), as after TLS.
    private async Task<ElementOutcome> AnswerSaslAsync(XElement element)
    {
        var name = element.Name;
        var answering = name == Auth ? login.StartAsync(element, offeredMechanisms, streamDomain, connection.TlsSession)
            : name == Response ? login.ContinueAsync(element)
            : name == Abort ? login.AbortAsync()
            : throw Refusal(element);
        await answering;
        if (login.BareJid is null)
        {
            return ElementOutcome.Continue;
        }

        binding = new XmppResourceBinding(login.BareJid, context, options.RandomSource, WriteAsync, TryBind);
        reader = new XmppStreamReader(connection, context.Limits.MaxMessageBytes);
        return ElementOutcome.RestartAfterLogin;
    }

    // RFC 6120 5.4.2: <proceed/> and the upgrade when a TLS upgrade is available (a certificate or
    // TLS-SRP) and the connection is not yet TLS; otherwise the TLS <failure/>, the close and no
    // more (5.4.2.2).
    private async Task<ElementOutcome> AnswerStartTlsAsync()
    {
        if (connection.TlsSession is null && options.IsTlsUpgradeAvailable)
        {
            context.Log.Note("Answered <starttls/> with <proceed/>.");
            await WriteAsync(XmppStreamText.Proceed);
            return ElementOutcome.RestartAfterTls;
        }

        context.Log.Note(connection.TlsSession is null
            ? "A <starttls/> arrived and neither a certificate nor TLS-SRP is available; answered the TLS failure and closed."
            : "A <starttls/> arrived on a connection already TLS; answered the TLS failure and closed.");
        await WriteAsync(XmppStreamText.TlsFailureAndClose);
        return ElementOutcome.EndStream;
    }

    private string StreamDomain(string? to)
    {
        var domain = to is null ? domains.FirstOrDefault() : XmppDomains.Normalized(to);
        return domain is not null && domains.Contains(domain)
            ? domain
            : throw new XmppStreamErrorException(XmppStreamErrors.HostUnknown, $"The stream header's to named {to ?? "no domain"}, and no such domain is served");
    }

    // RFC 6120 4.7.5: a major version of 1 opens a 1.0 stream, the lower of the two; no version,
    // or another major version, is a version this server does not speak (4.9.3.25).
    private static void RequireVersion1(string? version)
    {
        if (!IsMajorVersion1(version))
        {
            throw new XmppStreamErrorException(
                XmppStreamErrors.UnsupportedVersion, $"The stream header's version was {version ?? "missing"}");
        }
    }

    // "major.minor", two non-negative integers (4.7.5), the major one 1.
    private static bool IsMajorVersion1(string? version) =>
        version is not null && version.All(character => char.IsAsciiDigit(character) || character == '.') &&
        Version.TryParse(version, out var parsed) && parsed.Build < 0 && parsed.Major == 1;

    // Before login, no other first-level element is served: a stanza is not authorized (5.3.1
    // before TLS, 4.9.3.12), any other element in jabber:client is not a stanza type, and any other
    // element is not allowed in this phase.
    private static XmppStreamErrorException Refusal(XElement element)
    {
        var name = element.Name;
        if (name.NamespaceName != XmppNamespaces.Client)
        {
            return new(XmppStreamErrors.PolicyViolation, $"The element {name} is not allowed before authentication");
        }

        return IsStanza(name)
            ? new(XmppStreamErrors.NotAuthorized, $"A {name.LocalName} stanza arrived before authentication")
            : NotAStanza(name);
    }

    // After login only stanzas are allowed: <starttls/> and <auth/> are policy-violation (decision 3).
    private static XElement RequireStanza(XElement element)
    {
        var name = element.Name;
        if (name.NamespaceName != XmppNamespaces.Client)
        {
            throw new XmppStreamErrorException(XmppStreamErrors.PolicyViolation, $"The element {name} is not allowed after authentication");
        }

        return IsStanza(name) ? element : throw NotAStanza(name);
    }

    private static bool IsStanza(XName name) => name.LocalName is "message" or "presence" or "iq";

    private static XmppStreamErrorException NotAStanza(XName name) =>
        new(XmppStreamErrors.UnsupportedStanzaType, $"The element {name.LocalName} is not a stanza");

    // ADR-0006 section 5: the idle timeout or maximum duration is connection-timeout, shutdown is
    // system-shutdown. The exchange's token is already cancelled, so only the closing deadline
    // bounds the farewell.
    private async Task SayFarewellAsync()
    {
        var condition = context.IsCancelledForALimit ? XmppStreamErrors.ConnectionTimeout : XmppStreamErrors.SystemShutdown;
        context.Log.Note($"The exchange was cancelled; answered the stream error {condition} and closed.");
        try
        {
            await CloseWithErrorAsync(condition, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
        }
    }

    // Writes the stream error, preceded by a response header when none was sent (RFC 6120 4.9.1.1),
    // behind the bytes already queued, and completes the writes. At the closing deadline it gives
    // up, notes that, and leaves the connection to close without an abort.
    private async Task CloseWithErrorAsync(string condition, CancellationToken cancellationToken)
    {
        StartClosingDeadline();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, closingDeadline.Token);
        try
        {
            if (!headerSent)
            {
                await WriteHeaderAsync(domains.FirstOrDefault(), XmppStreamText.DefaultLanguage, cancellation.Token);
            }

            await WriteAsync(XmppStreamText.ErrorAndClose(condition), cancellation.Token);

            // The wait is cut off too: a TLS connection's close_notify takes no token.
            await connection.CompleteWritesAsync(cancellation.Token).AsTask().WaitAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (closingDeadline.IsCancellationRequested)
        {
            context.Log.Note($"The stream error {condition} was not written and the writes completed within the one-second write deadline; closed.");
        }
        catch (IOException failure)
        {
            context.Log.Note($"The connection failed ({failure.Message}).");
        }
    }

    private Task WriteHeaderAsync(string domain, string language) => WriteHeaderAsync(domain, language, context.CancellationToken);

    private async Task WriteHeaderAsync(string? domain, string language, CancellationToken cancellationToken)
    {
        headerSent = true;
        var id = options.RandomSource.NextHexDigits(XmppStreamText.StreamIdHexDigits);
        await WriteAsync(XmppStreamText.ResponseHeader(domain, id, language), cancellationToken);
    }

    private Task WriteAsync(string text) => WriteAsync(text, context.CancellationToken);

    // This stream's own answers and stanzas other streams route to it are written one after
    // another, in the order they were asked for, never interleaved. A write given up on while it
    // waits its turn still leaves the ones ahead of it to be waited for.
    private Task WriteAsync(string text, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        lock (writeOrder)
        {
            var write = WriteAfterAsync(lastWrite, bytes, cancellationToken);
            lastWrite = BothEndedAsync(lastWrite, write);
            return write;
        }
    }

    // The wait for its turn and the write both end at the token or at the closing deadline.
    private async Task WriteAfterAsync(Task previous, byte[] bytes, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, closingDeadline.Token);
        await previous.WaitAsync(cancellation.Token);
        await connection.WriteAsync(bytes, cancellation.Token);
    }

    // Never fails: a write's failure is its own caller's, and the next write only waits its turn.
    private static async Task BothEndedAsync(Task previous, Task write)
    {
        await previous;
        await write.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
