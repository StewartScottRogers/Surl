using System.Globalization;
using Surl.Content;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// Answers each upgrade request read from one connection, as <see cref="WsProtocolServer"/>
/// describes, and says whether the connection stays open for another.
/// </summary>
internal sealed partial class WebSocketUpgradeResponder
{
    /// <summary>
    /// How long a refusal - any answer that closes the connection because of the request - may
    /// take to write before the server gives up on it (ADR-0006 section 5, ADR-0019).
    /// </summary>
    public static readonly TimeSpan RefusalWriteDeadline = TimeSpan.FromSeconds(1);

    // Every other failure to read a head is a malformed head: 400 (ADR-0071 decision 1, check 1).
    private static readonly Dictionary<HttpRequestHeadReadOutcome, HttpStatus> StatusesForHeadsNotRead = new()
    {
        [HttpRequestHeadReadOutcome.UnsupportedVersion] = HttpStatus.HttpVersionNotSupported,
        [HttpRequestHeadReadOutcome.HeadTooLarge] = HttpStatus.RequestHeaderFieldsTooLarge,
        [HttpRequestHeadReadOutcome.HeadTimedOut] = HttpStatus.RequestTimeout,
    };

    private readonly IConnection connection;
    private readonly HttpConnectionReader reader;
    private readonly ExchangeContext context;
    private readonly ContentStore contentStore;
    private readonly WebSocketLoginJudge loginJudge;
    private readonly WebSocketHandshakePolicy policy;
    private readonly WebSocketLingeringClose lingeringClose;

    // The WWW-Authenticate values the authentication session gave for the request being
    // answered, written on whatever answer it gets; none before a request is judged.
    private IReadOnlyList<string> wwwAuthenticateValues = [];

    /// <summary>
    /// Creates a responder for one connection.
    /// </summary>
    /// <param name="connection">Where answers are written.</param>
    /// <param name="reader">The connection's reader, through which the lingering close reads.</param>
    /// <param name="context">The exchange: its clock, limits, log and cancellation.</param>
    /// <param name="contentStore">Where request paths are looked up.</param>
    /// <param name="authenticationSession">The connection's authentication session, which judges every upgrade request.</param>
    /// <param name="echoesMessages">Whether an upgrade echoes client messages (<c>--ws-echo</c>) instead of sending its path.</param>
    /// <param name="subprotocols">The subprotocols the server speaks; empty for none (ADR-0225 decision 2).</param>
    /// <param name="requiresSubprotocol">Whether an upgrade whose offer names none of them is refused (<c>--ws-subprotocol-required</c>).</param>
    public WebSocketUpgradeResponder(IConnection connection, HttpConnectionReader reader, ExchangeContext context, ContentStore contentStore, IHttpAuthenticationSession authenticationSession, bool echoesMessages, WebSocketSubprotocolSet subprotocols, bool requiresSubprotocol)
    {
        policy = new WebSocketHandshakePolicy(context, contentStore, echoesMessages, subprotocols, requiresSubprotocol);
        this.connection = connection;
        this.reader = reader;
        this.context = context;
        this.contentStore = contentStore;
        loginJudge = new WebSocketLoginJudge(authenticationSession, context);
        lingeringClose = new WebSocketLingeringClose(reader, context);
    }

    /// <summary>
    /// Answers an upgrade request whose head was read, in ADR-0071 decision 1's order: the
    /// <c>Host</c>, the login, the method and WebSocket fields, then the path.
    /// </summary>
    /// <param name="head">The request head.</param>
    /// <returns><see langword="true"/> when the connection stays open for another upgrade request.</returns>
    public async Task<bool> AnswerUpgradeRequestAsync(HttpRequestHead head)
    {
        wwwAuthenticateValues = [];
        if (head.GetFieldValues("Host").Count != 1)
        {
            return await RefuseAsync(WebSocketUpgradeRefusal.WithoutFields(HttpStatus.BadRequest, "the request does not carry exactly one Host field"));
        }

        var verdict = await JudgeLoginAsync(head);
        wwwAuthenticateValues = verdict.WwwAuthenticateValues;

        return verdict.Outcome switch
        {
            HttpAuthenticationOutcome.Proceed => await AnswerLetInRequestAsync(head, verdict.AccountName),
            HttpAuthenticationOutcome.Challenge => await ChallengeAsync(head),
            _ => await RefuseAsync(WebSocketUpgradeRefusal.WithoutFields(HttpStatus.Forbidden, "the authentication policy forbade the upgrade")),
        };
    }

    /// <summary>
    /// Answers a connection on which no request head could be read: nothing when the client
    /// closed it or never sent a byte before the head timeout, otherwise the refusal the HTTP
    /// server answers the same outcome with (ADR-0071 decision 1, check 1).
    /// </summary>
    /// <param name="outcome">Why no head was read.</param>
    /// <returns><see langword="false"/>: the connection never stays open after this.</returns>
    public Task<bool> AnswerHeadNotReadAsync(HttpRequestHeadReadOutcome outcome)
    {
        wwwAuthenticateValues = [];
        if (outcome is HttpRequestHeadReadOutcome.ConnectionClosed or HttpRequestHeadReadOutcome.ConnectionClosedBeforeHeadEnded)
        {
            context.Log.Note($"The client closed the connection: {outcome}.");

            return Task.FromResult(false);
        }

        if (outcome is HttpRequestHeadReadOutcome.HeadTimedOutBeforeAnyByte)
        {
            context.Log.Note($"No request head was read: {outcome}; closed with no bytes.");

            return Task.FromResult(false);
        }

        var status = StatusesForHeadsNotRead.GetValueOrDefault(outcome, HttpStatus.BadRequest);

        return RefuseAsync(WebSocketUpgradeRefusal.WithoutFields(status, $"no request head was read ({outcome})"));
    }

    private Task<HttpAuthenticationVerdict> JudgeLoginAsync(HttpRequestHead head) =>
        loginJudge.JudgeAsync(head.Method, head.RequestTarget, head.Fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value)));

    // A 401 keeps the connection, its next request read as a new upgrade request, as ADR-0032
    // section 4 has it for HTTP - unless the request was HTTP/1.0, said Connection: close, or
    // announced a body that is never read; then it is a refusal like every other.
    private async Task<bool> ChallengeAsync(HttpRequestHead head)
    {
        var refusal = WebSocketUpgradeRefusal.WithoutFields(HttpStatus.Unauthorized, "a login is needed");
        var keepsConnectionOpen = head.Version.Minor >= 1
            && !WebSocketUpgradeChecks.ListsToken(head, "Connection", "close")
            && HttpRequestBodyFraming.Of(head).Kind == HttpRequestBodyFramingKind.None;
        if (!keepsConnectionOpen)
        {
            return await RefuseAsync(refusal);
        }

        NoteRefusal(refusal, "the connection stays open");
        await connection.WriteAsync(RefusalHead(refusal, false).ToBytes(), context.CancellationToken);

        return true;
    }

    // The WebSocket fields first, then a fault rule's chosen close (ADR-0134 decision 3), then the
    // path, or the echo.
    private async Task<bool> AnswerLetInRequestAsync(HttpRequestHead head, string? accountName)
    {
        var path = RequestPath(head.RequestTarget);
        var offer = WebSocketSubprotocolOffer.Read(head);
        if ((WebSocketUpgradeChecks.FindRefusal(head) ?? policy.FindSubprotocolRefusal(offer)) is { } refusal)
        {
            return await RefuseAsync(refusal);
        }

        var upgrade = new LetInUpgrade(head, path, accountName, offer);

        var found = await HttpCommandFaults.FindAndApplyWithClientOutcomeAsync(context, head.Method, path, accountName, connection);
        if (found.ClientLeft is PeerWatchOutcome.PeerClosed or PeerWatchOutcome.PeerReset)
        {
            connection.Abort();

            return false;
        }

        var rule = found.Rule;
        if (rule is { Kind: FaultKind.Drop })
        {
            connection.Abort();

            return false;
        }

        if (policy.ChosenCloseOf(rule, path) is { } chosenClose)
        {
            return await AcceptAndCloseAsync(upgrade, chosenClose);
        }

        // A chosen subprotocol replaces the file and the echo, so no path is looked up (ADR-0225 decision 2).
        var chosen = policy.Subprotocols.Choose(offer.Names);

        return chosen is not null || policy.EchoesMessages ? await AcceptAsync(upgrade, null, chosen) : await AnswerPathAsync(upgrade);
    }

    // Check 10: a file, or a directory when listings are on; under --ws-echo the path is not looked up (ADR-0071 decision 4).
    private Task<bool> AnswerPathAsync(LetInUpgrade upgrade)
    {
        var (entry, refusal) = policy.LookUpPath(upgrade.Path);

        return refusal is null ? AcceptAsync(upgrade, entry, null) : RefuseAsync(refusal);
    }

    // The 101 (ADR-0071 decision 2), then the frame exchange and its close (decisions 4 to 7).
    // The 101 names the one subprotocol chosen, none when there is none (RFC 6455 section 4.2.2;
    // ADR-0225 decision 2). The choice is published before the 101 is written, as the client waits
    // on the 101 (BL-2892).
    private async Task<bool> AcceptAsync(LetInUpgrade upgrade, WebSocketServedEntry? entry, IWebSocketSubprotocol? chosen)
    {
        var accepted = AcceptanceOf(upgrade, chosen is null ? [] : [chosen.Name]);
        var path = upgrade.Path;

        context.Log.Note(entry is null ? $"WebSocket upgrade accepted for {path}, {WebSocketHandshakePolicy.DescribeNonFile(chosen)}" : $"WebSocket upgrade accepted for {path}");
        policy.PublishOpened("1.1", path, upgrade.AccountName, upgrade.Offer, chosen);
        await connection.WriteAsync(accepted.ToBytes(), context.CancellationToken);
        using var exchange = new WebSocketExchange(new ConnectionWebSocketTransport(connection, reader, lingeringClose), context, contentStore);
        await exchange.RunAsync(entry, chosen?.StartSession(policy.SessionContextOf(upgrade.AccountName, exchange)));

        return false;
    }

    private HttpResponseHead AcceptanceOf(LetInUpgrade upgrade, IReadOnlyList<string> serverSubprotocols) =>
        WebSocketUpgradeAcceptance.Accept(upgrade.Head, serverSubprotocols, context.TimeProvider.GetUtcNow()).ResponseHead
            .AddChallengeFields(wwwAuthenticateValues);

    // An upgrade that passed every check: its head, the path asked for, the login's account and
    // what the client offered.
    private sealed record LetInUpgrade(HttpRequestHead Head, string Path, string? AccountName, WebSocketSubprotocolOffer Offer);

    // A refusal gets one second to be written and half-closed; past that the server gives up
    // on it and leaves the close to the engine's dispose, never an abort (ADR-0006, section 5).
    // Once the refusal is written, what the client still sends is read and thrown away.
    private async Task<bool> RefuseAsync(WebSocketUpgradeRefusal refusal)
    {
        NoteRefusal(refusal, "closed");
        if (await TryWriteRefusalAsync(refusal))
        {
            await lingeringClose.LingerAsync(context.CancellationToken);
        }

        return false;
    }

    private async Task<bool> TryWriteRefusalAsync(WebSocketUpgradeRefusal refusal)
    {
        using var deadline = new CancellationTokenSource(RefusalWriteDeadline, context.TimeProvider);
        using var deadlineOrExchange = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken, deadline.Token);
        try
        {
            await connection.WriteAsync(RefusalHead(refusal, true).ToBytes(), deadlineOrExchange.Token);
            await connection.CompleteWritesAsync(deadlineOrExchange.Token);
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            context.Log.Note($"The {refusal.Status.Code} was not written within its {RefusalWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.");

            return false;
        }

        return true;
    }

    private void NoteRefusal(WebSocketUpgradeRefusal refusal, string then) =>
        context.Log.Note($"WebSocket upgrade refused: {refusal.Status.Code} {refusal.Status.ReasonPhrase}: {refusal.FailedCheck}; {then}.");

    // ADR-0071 decision 1: Date, Server, the refusal's own fields, Content-Length: 0, the
    // challenges, and Connection: close on every refusal but a 401 that keeps the connection.
    private HttpResponseHead RefusalHead(WebSocketUpgradeRefusal refusal, bool closesConnection)
    {
        var head = new HttpResponseHead(refusal.Status)
            .AddField("Date", FormatHttpDate(context.TimeProvider.GetUtcNow()))
            .AddField("Server", HttpResponseHead.ServerName);
        foreach (var field in refusal.Fields)
        {
            head.AddField(field.Key, field.Value);
        }

        return head
            .AddField("Content-Length", "0")
            .AddChallengeFields(wwwAuthenticateValues)
            .AddField("Connection", closesConnection ? "close" : null);
    }

    // The path of the request target, without its query.
    private static string RequestPath(string requestTarget)
    {
        var query = requestTarget.IndexOf('?', StringComparison.Ordinal);

        return query < 0 ? requestTarget : requestTarget[..query];
    }

    // IMF-fixdate (RFC 9110, section 5.6.7): "r" is exactly that format, in UTC.
    private static string FormatHttpDate(DateTimeOffset time) => time.ToUniversalTime().ToString("r", CultureInfo.InvariantCulture);
}
