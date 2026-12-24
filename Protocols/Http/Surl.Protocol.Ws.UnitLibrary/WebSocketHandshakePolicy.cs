using System.Text;
using Surl.Content;
using Surl.HttpMessage;
using Surl.Protocol.Abstractions;
using Surl.WebSocket;

namespace Surl.Protocol.Ws;

/// <summary>
/// What the HTTP/1.1 upgrade and the HTTP/2 and HTTP/3 extended <c>CONNECT</c> decide the same way (ADR-0227 decision 1): which
/// subprotocol offers are refused, whether a path is served, which fault rule's chosen close applies, and the events and
/// session context a let-in WebSocket gets. Written once, so the three versions cannot drift.
/// </summary>
internal sealed class WebSocketHandshakePolicy(
    ExchangeContext context,
    ContentStore contentStore,
    bool echoesMessages,
    WebSocketSubprotocolSet subprotocols,
    bool requiresSubprotocol)
{
    /// <summary>Whether an upgrade that chooses no subprotocol echoes client messages instead of sending its path.</summary>
    public bool EchoesMessages => echoesMessages;

    /// <summary>The subprotocols the server speaks.</summary>
    public WebSocketSubprotocolSet Subprotocols => subprotocols;

    /// <summary>
    /// RFC 6455 section 4.1 gives <c>Sec-WebSocket-Protocol</c> as a list of tokens: a server that speaks subprotocols
    /// refuses a field that is not one, and, when asked to (<c>--ws-subprotocol-required</c>), an offer that names none it
    /// serves. A server with none configured answers as it always did.
    /// </summary>
    /// <param name="offer">The client's offer.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public WebSocketUpgradeRefusal? FindSubprotocolRefusal(WebSocketSubprotocolOffer offer)
    {
        if (subprotocols.Count == 0)
        {
            return null;
        }

        if (!offer.IsWellFormed)
        {
            return WebSocketUpgradeRefusal.WithoutFields(HttpStatus.BadRequest, "Sec-WebSocket-Protocol is not a comma-separated list of tokens");
        }

        return requiresSubprotocol && subprotocols.Choose(offer.Names) is null
            ? WebSocketUpgradeRefusal.WithoutFields(HttpStatus.BadRequest, $"the offer ({string.Join(", ", offer.Names)}) names no subprotocol this server speaks")
            : null;
    }

    /// <summary>
    /// Whether the request path is served: a file, or a directory when listings are on, after the content store's exposure
    /// checks; anything else is answered as absent (ADR-0006 section 2).
    /// </summary>
    /// <param name="path">The request path without its query.</param>
    /// <returns>The entry to serve, or the refusal.</returns>
    public (WebSocketServedEntry? Entry, WebSocketUpgradeRefusal? Refusal) LookUpPath(string path)
    {
        var mapping = contentStore.MapRequestPath(path);
        if (!mapping.IsMapped)
        {
            return (null, WebSocketUpgradeRefusal.WithoutFields(HttpStatus.NotFound, $"the path {path} was refused ({mapping.Refusal})"));
        }

        var status = contentStore.GetEntryStatus(mapping);
        var whyNotFound = WhyMappedPathIsNotServed(status, path);

        return whyNotFound is null
            ? (new WebSocketServedEntry(path, mapping, status!), null)
            : (null, WebSocketUpgradeRefusal.WithoutFields(HttpStatus.NotFound, whyNotFound));
    }

    // Null when a mapped path is served: a file, or a directory when listings are on. A status
    // is only ever a file's or a directory's.
    private string? WhyMappedPathIsNotServed(ContentEntryStatus? status, string path)
    {
        if (status is null)
        {
            return $"nothing exists at {path}";
        }

        return status.Kind == ContentEntryKind.File || contentStore.ExposureOptions.ListDirectories
            ? null
            : $"{path} is a directory and directory listings are off";
    }

    /// <summary>
    /// The chosen close a fault rule names for an upgrade let in, or null when none applies or its reply is not a close code
    /// RFC 6455 section 7.4 allows on the wire with a reason that fits a CLOSE frame.
    /// </summary>
    /// <param name="rule">The rule the fault plan found, if any.</param>
    /// <param name="path">The request path.</param>
    /// <returns>The chosen close, or <see langword="null"/>.</returns>
    public WebSocketChosenClose? ChosenCloseOf(FaultRule? rule, string path)
    {
        if (rule is not { Kind: FaultKind.Error })
        {
            return null;
        }

        if (!TryReadChosenClose(rule.Reply, out var code, out var reason))
        {
            context.Log.Note($"WebSocket upgrade for {path}: fault rule {rule.Id}'s reply does not fit the WebSocket close shape; answered as without it.");

            return null;
        }

        return new WebSocketChosenClose(rule, path, code, reason);
    }

    // A close code allowed on the wire, then, after one space, an optional non-empty reason that
    // fits a CLOSE frame as UTF-8.
    private static bool TryReadChosenClose(string? reply, out ushort code, out string reason)
    {
        var fits = HttpCommandFaults.TrySplitCode(reply, out var number, out var text) && WebSocketCloseCodes.IsAllowedOnTheWire(number);
        code = (ushort)number;
        reason = text ?? string.Empty;

        return fits && (text is null || IsCloseReason(text));
    }

    private static bool IsCloseReason(string text) =>
        text.Length > 0 && Encoding.UTF8.GetByteCount(text) <= WebSocketFrameEncoder.MaxCloseReasonBytes;

    /// <summary>
    /// Publishes the subprotocol negotiation, then the open itself, both before the client is answered, as the client
    /// waits on the answer (BL-2892).
    /// </summary>
    /// <param name="httpVersion">The HTTP version the WebSocket opens on: <c>1.1</c>, <c>2</c> or <c>3</c>.</param>
    /// <param name="path">The request path.</param>
    /// <param name="accountName">The login's account, or <see langword="null"/>.</param>
    /// <param name="offer">What the client offered.</param>
    /// <param name="chosen">The subprotocol chosen, or <see langword="null"/>.</param>
    public void PublishOpened(string httpVersion, string path, string? accountName, WebSocketSubprotocolOffer offer, IWebSocketSubprotocol? chosen)
    {
        PublishNegotiated(accountName, offer, chosen);
        context.Events.Publish(new WebSocketOpenedEvent(context.ExchangeId, context.Scheme, accountName, httpVersion, path, chosen?.Name ?? string.Empty));
    }

    /// <summary>Publishes the negotiation alone, for an upgrade answered with a chosen close.</summary>
    /// <param name="accountName">The login's account, or <see langword="null"/>.</param>
    /// <param name="offer">What the client offered.</param>
    /// <param name="chosen">The subprotocol chosen, or <see langword="null"/>.</param>
    public void PublishNegotiated(string? accountName, WebSocketSubprotocolOffer offer, IWebSocketSubprotocol? chosen) =>
        context.Events.Publish(new WebSocketSubprotocolEvent(
            context.ExchangeId, context.Scheme, accountName, WebSocketSubprotocolPhase.Negotiated, chosen?.Name ?? string.Empty, offer.Names, string.Empty, string.Empty, string.Empty));

    /// <summary>The context a chosen subprotocol's session starts with.</summary>
    /// <param name="accountName">The login's account, or <see langword="null"/>.</param>
    /// <param name="sender">What the session sends its messages through.</param>
    /// <returns>The session context.</returns>
    public WebSocketSubprotocolContext SessionContextOf(string? accountName, IWebSocketMessageSender sender) =>
        new(context.TimeProvider, context.Log, context.Events, context.ExchangeId, ReportedListenUrl.Format(context.ListenUrl), context.Scheme, accountName, sender);

    /// <summary>
    /// Check 6 of ADR-0227 decision 2, the same over HTTP/2 and HTTP/3: exactly one <c>sec-websocket-version</c> field, <c>13</c>
    /// (RFC 6455 section 4.4; ADR-0071).
    /// </summary>
    /// <param name="fields">The request's regular fields, lowercase names.</param>
    /// <returns>The <c>426</c> refusal, or <see langword="null"/> when the version is right.</returns>
    public static WebSocketUpgradeRefusal? FindVersionRefusal(IEnumerable<KeyValuePair<string, string>> fields)
    {
        var versions = fields.Where(field => field.Key == "sec-websocket-version").ToList();

        return versions.Count == 1 && versions[0].Value == WebSocketUpgradeChecks.SupportedVersion ? null : NotVersion13;
    }

    /// <summary>The path of a <c>:path</c>, without its query.</summary>
    /// <param name="target">The <c>:path</c>.</param>
    /// <returns>The path.</returns>
    public static string PathOf(string target)
    {
        var query = target.IndexOf('?', StringComparison.Ordinal);

        return query < 0 ? target : target[..query];
    }

    /// <summary>The offer is read from the same fields the HTTP/1.1 upgrade reads it from.</summary>
    /// <param name="target">The <c>:path</c>.</param>
    /// <param name="fields">The request's regular fields.</param>
    /// <returns>The fields as the head of an HTTP/1.1 <c>GET</c>.</returns>
    public static HttpRequestHead AsHttp1Head(string target, IEnumerable<KeyValuePair<string, string>> fields) =>
        new("GET", target, new Version(1, 1), fields.Select(field => new HttpRequestField(field.Key, field.Value)));

    /// <summary>The <c>date</c> of an answer: IMF-fixdate (RFC 9110, section 5.6.7), which <c>"r"</c> is exactly, in UTC.</summary>
    /// <returns>The date text.</returns>
    public string FormatHttpDate() => context.TimeProvider.GetUtcNow().ToUniversalTime().ToString("r", System.Globalization.CultureInfo.InvariantCulture);

    private static readonly WebSocketUpgradeRefusal NotVersion13 = new(
        WebSocketHttpStatuses.UpgradeRequired, "sec-websocket-version is not exactly one 13", [new("Sec-WebSocket-Version", WebSocketUpgradeChecks.SupportedVersion)]);

    /// <summary>Describes what a let-in WebSocket does, for the exchange log.</summary>
    /// <param name="chosen">The subprotocol chosen, or <see langword="null"/>.</param>
    /// <returns>The description.</returns>
    public static string DescribeNonFile(IWebSocketSubprotocol? chosen) =>
        chosen is null ? "echoing" : $"speaking {chosen.Name}";
}
