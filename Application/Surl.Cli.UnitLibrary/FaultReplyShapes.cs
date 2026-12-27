using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace Surl.Cli;

/// <summary>
/// The error shape each scheme's <c>--fault error</c> <c>reply</c> must fit (ADR-0124 decision 4's
/// reply tables), so a chosen error is one the protocol allows. A code and its text are separated
/// by the first space. Of the extended schemes, <c>coap</c>, <c>mcp</c> and <c>signalr</c> and
/// their secure twins have rows (ADR-0144), as do <c>s3</c>, <c>az</c>, <c>abfs</c>, <c>abfss</c>
/// and <c>gs</c> (BL-983), and <c>dns</c>, <c>redis</c> and <c>rediss</c> (BL-986), and <c>amqp</c>, <c>amqp1</c>, <c>kafka</c>,
/// <c>mqtt5</c> and <c>nats</c> with their secure twins (BL-1015, ADR-0124 decision 9), and <c>socks4</c>, <c>socks4a</c>, <c>socks5</c> and <c>socks5h</c> (BL-1061), and <c>stomp</c> and <c>stomps</c> (BL-1062), and <c>xmpp</c> and <c>xmpps</c> (BL-1063), and <c>socketio</c> and <c>socketios</c> (BL-1064), and <c>webtransport</c> (BL-1065), and <c>masque</c> (BL-2690, the status its <c>CONNECT</c> is answered), and <c>http-proxy</c> and <c>https-proxy</c>, the HTTP and HTTPS proxy's own schemes (ADR-0160), and <c>grpc</c> and <c>grpcs</c> (BL-1188), and <c>oci</c> (BL-1189); the others have none yet (BL-834).
/// </summary>
internal static class FaultReplyShapes
{
    private static readonly FrozenDictionary<string, Func<string, bool>> FitsByScheme = new Dictionary<string, Func<string, bool>>(StringComparer.Ordinal)
    {
        ["abfs"] = IsObjectStoreError,
        ["abfss"] = IsObjectStoreError,
        ["az"] = IsObjectStoreError,
        ["amqp"] = IsAmqp0Exception,
        ["amqp1"] = IsAmqp1Error,
        ["amqp1s"] = IsAmqp1Error,
        ["amqps"] = IsAmqp0Exception,
        ["coap"] = IsCoapResponseCode,
        ["coaps"] = IsCoapResponseCode,
        ["dict"] = reply => IsCodeWithText(reply, 500, 599),
        ["dns"] = IsDnsResponseCode,
        ["ftp"] = reply => IsCodeWithText(reply, 400, 599),
        ["ftps"] = reply => IsCodeWithText(reply, 400, 599),
        ["gopher"] = IsText,
        ["grpc"] = IsGrpcStatus,
        ["grpcs"] = IsGrpcStatus,
        ["gs"] = IsObjectStoreError,
        ["gophers"] = IsText,
        ["http"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["http-proxy"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["https"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["https-proxy"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["imap"] = IsImapResponse,
        ["imaps"] = IsImapResponse,
        ["kafka"] = IsKafkaErrorCode,
        ["kafkas"] = IsKafkaErrorCode,
        ["ldap"] = IsLdapResult,
        ["ldaps"] = IsLdapResult,
        ["mcp"] = IsJsonRpcError,
        ["mcps"] = IsJsonRpcError,
        ["mqtt"] = IsMqttReasonCode,
        ["mqtt5"] = IsMqttReasonCode,
        ["mqtt5+ws"] = IsMqttReasonCode,
        ["mqtt5s"] = IsMqttReasonCode,
        ["mqtts"] = IsMqttReasonCode,
        ["nats"] = IsNatsErrorText,
        ["natss"] = IsNatsErrorText,
        ["oci"] = IsOciError,
        ["pop3"] = IsText,
        ["pop3s"] = IsText,
        ["memcached"] = IsText,
        ["memcacheds"] = IsText,
        ["redis"] = IsText,
        ["rediss"] = IsText,
        ["rtsp"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["stomp"] = IsText,
        ["stomps"] = IsText,
        ["signalr"] = IsText,
        ["signalrs"] = IsText,
        ["socketio"] = IsText,
        ["socketios"] = IsText,
        ["s3"] = IsObjectStoreError,
        ["scp"] = IsText,
        ["sftp"] = reply => IsCodeWithText(reply, 2, 8),
        ["masque"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["smb"] = IsNtStatusError,
        ["smbs"] = IsNtStatusError,
        ["socks4"] = reply => IsSocksReplyCode(reply, 91, 93),
        ["socks4a"] = reply => IsSocksReplyCode(reply, 91, 93),
        ["socks5"] = reply => IsSocksReplyCode(reply, 1, 8),
        ["socks5h"] = reply => IsSocksReplyCode(reply, 1, 8),
        ["smtp"] = reply => IsCodeWithText(reply, 400, 599),
        ["smtps"] = reply => IsCodeWithText(reply, 400, 599),
        ["telnet"] = IsText,
        ["xmpp"] = IsXmppStanzaErrorCondition,
        ["xmpps"] = IsXmppStanzaErrorCondition,
        ["tftp"] = reply => IsCodeWithText(reply, 0, 7),
        ["webtransport"] = reply => IsCodeWithOptionalText(reply, 400, 599),
        ["ws"] = IsWebSocketClose,
        ["wss"] = IsWebSocketClose,
        ["wireguard"] = DoesNotApply,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="scheme"/> has an error shape a reply can be checked against.</summary>
    /// <param name="scheme">A lower-case scheme.</param>
    /// <returns><see langword="true"/> for an original scheme.</returns>
    public static bool HasShape(string scheme) => FitsByScheme.ContainsKey(scheme);

    /// <summary>Whether <paramref name="reply"/> fits the error shape of <paramref name="scheme"/>.</summary>
    /// <param name="scheme">A lower-case scheme for which <see cref="HasShape"/> holds.</param>
    /// <param name="reply">The reply, decoded; never empty.</param>
    /// <returns><see langword="true"/> when the protocol allows the reply as an error.</returns>
    public static bool Fits(string scheme, string reply) => FitsByScheme[scheme](reply);

    private static bool IsText(string reply) => reply.Length > 0;

    /// <summary>The WireGuard peer answers no request with an error (ADR-0219 decision 6), so no reply fits as one and an <c>error</c> fault for it is refused.</summary>
    private static bool DoesNotApply(string reply) => false;

    /// <summary>A status 400 to 599 and one of the OCI Distribution Specification v1.1.0 error codes (BL-1189).</summary>
    private static bool IsOciError(string reply) =>
        IsCodeWithText(reply, 400, 599) && OciErrorCodes.Contains(reply[(reply.IndexOf(' ', StringComparison.Ordinal) + 1)..]);

    private static readonly FrozenSet<string> OciErrorCodes = new[]
    {
        "BLOB_UNKNOWN", "BLOB_UPLOAD_INVALID", "BLOB_UPLOAD_UNKNOWN", "DIGEST_INVALID", "MANIFEST_BLOB_UNKNOWN", "MANIFEST_INVALID",
        "MANIFEST_UNKNOWN", "NAME_INVALID", "NAME_UNKNOWN", "SIZE_INVALID", "UNAUTHORIZED", "DENIED", "UNSUPPORTED", "TOOMANYREQUESTS",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A gRPC status code 1 to 16 (never 0, <c>OK</c>) and an optional message (BL-1188).</summary>
    private static bool IsGrpcStatus(string reply) => IsCodeWithOptionalText(reply, 1, 16);

    /// <summary>A status 400 to 599 and an error code word, as the object-store services write them (<c>503 SlowDown</c>).</summary>
    private static bool IsObjectStoreError(string reply) => IsCodeWithText(reply, 400, 599);

    private static bool IsCodeWithText(string reply, int lowest, int highest) =>
        TrySplitCode(reply, out var code, out var text) && code >= lowest && code <= highest && !string.IsNullOrEmpty(text);

    private static bool IsCodeWithOptionalText(string reply, int lowest, int highest) =>
        TrySplitCode(reply, out var code, out var text) && code >= lowest && code <= highest && text != string.Empty;

    /// <summary>
    /// A close code RFC 6455 section 7.4 allows on the wire - 1000 to 1014 less 1004 to 1006, and
    /// 3000 to 4999 - and an optional non-empty reason of at most 123 UTF-8 bytes (ADR-0134 decision 4).
    /// </summary>
    private static bool IsWebSocketClose(string reply) =>
        IsCodeWithOptionalText(reply, 1000, 4999)
        && TrySplitCode(reply, out var code, out var reason)
        && IsWebSocketCloseCodeAllowedOnTheWire(code)
        && (reason is null || Encoding.UTF8.GetByteCount(reason) <= MaximumWebSocketCloseReasonBytes);

    /// <summary>The most UTF-8 bytes a close reason may take: a control frame's 125 less the two-byte code.</summary>
    private const int MaximumWebSocketCloseReasonBytes = 123;

    /// <summary>
    /// Whether a close code 1000 to 4999 is one RFC 6455 section 7.4 lets an endpoint send. The caller has
    /// already bounded the code to 1000 to 4999, so no lower or upper bound is tested again here.
    /// </summary>
    private static bool IsWebSocketCloseCodeAllowedOnTheWire(int code) =>
        code is <= 1003 or (>= 1007 and <= 1014) or >= 3000;

    /// <summary><c>NO</c> or <c>BAD</c>, in any case, and text.</summary>
    private static bool IsImapResponse(string reply)
    {
        var space = reply.IndexOf(' ', StringComparison.Ordinal);
        var word = space < 0 ? reply : reply[..space];
        return space > 0
            && space < reply.Length - 1
            && (word.Equals("NO", StringComparison.OrdinalIgnoreCase) || word.Equals("BAD", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A resultCode 1 to 80 other than referral (10) and saslBindInProgress (14), and diagnostic text.</summary>
    private static bool IsLdapResult(string reply) =>
        IsCodeWithText(reply, 1, 80) && TrySplitCode(reply, out var code, out _) && code is not (10 or 14);

    /// <summary>A stanza error condition of RFC 6120 section 8.3.3, alone (BL-1063).</summary>
    private static bool IsXmppStanzaErrorCondition(string reply) => XmppStanzaErrorConditions.Contains(reply);

    private static readonly FrozenSet<string> XmppStanzaErrorConditions = new[]
    {
        "bad-request", "conflict", "feature-not-implemented", "forbidden", "gone", "internal-server-error", "item-not-found", "jid-malformed",
        "not-acceptable", "not-allowed", "not-authorized", "policy-violation", "recipient-unavailable", "redirect", "registration-required",
        "remote-server-not-found", "remote-server-timeout", "resource-constraint", "service-unavailable", "subscription-required",
        "undefined-condition", "unexpected-request",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>A DNS RCODE 1 to 5 (FORMERR to REFUSED), a single digit, alone.</summary>
    private static bool IsDnsResponseCode(string reply) => reply.Length == 1 && reply[0] is >= '1' and <= '5';

    /// <summary>
    /// An AMQP 0-9-1 reply code from the specification's channel and connection exception lists
    /// (BL-1011's <c>TryReadException</c>), a space, and text of 1 to 255 UTF-8 bytes.
    /// </summary>
    private static bool IsAmqp0Exception(string reply) =>
        TrySplitCode(reply, out var code, out var text)
        && Amqp0ExceptionCodes.Contains(code)
        && !string.IsNullOrEmpty(text)
        && Encoding.UTF8.GetByteCount(text) <= byte.MaxValue;

    /// <summary>AMQP 0-9-1 section 1.2's channel (311, 312, 313, 403 to 406) and connection exception codes.</summary>
    private static readonly FrozenSet<int> Amqp0ExceptionCodes =
        new[] { 311, 312, 313, 403, 404, 405, 406, 320, 402, 501, 502, 503, 504, 505, 506, 530, 540, 541 }.ToFrozenSet();

    /// <summary>An AMQP 1.0 error condition symbol of printable characters with no space, a space, and a description (BL-1012's <c>ReadChosenError</c>).</summary>
    private static bool IsAmqp1Error(string reply)
    {
        var space = reply.IndexOf(' ', StringComparison.Ordinal);
        return space > 0
            && space < reply.Length - 1
            && !reply.AsSpan(0, space).ContainsAnyExceptInRange('!', '~');
    }

    /// <summary>A Kafka error code 1 to 127, alone (BL-1013).</summary>
    private static bool IsKafkaErrorCode(string reply) =>
        short.TryParse(reply, NumberStyles.None, CultureInfo.InvariantCulture, out var code) && code is >= 1 and <= 127;

    /// <summary>NATS <c>-ERR</c> text with no apostrophe, carriage return or line feed (BL-1031); the reply is never empty.</summary>
    private static bool IsNatsErrorText(string reply) => reply.IndexOfAny(['\'', '\r', '\n']) < 0;

    /// <summary>A SOCKS reply code alone: SOCKS4's 91 to 93, SOCKS5's <c>REP</c> 1 to 8 (BL-1061).</summary>
    private static bool IsSocksReplyCode(string reply, int lowest, int highest) =>
        TrySplitCode(reply, out var code, out var text) && text is null && code >= lowest && code <= highest;

    /// <summary>An MQTT 5 reason code 128 to 255, alone.</summary>
    private static bool IsMqttReasonCode(string reply) =>
        TrySplitCode(reply, out var code, out var text) && text is null && code is >= 128 and <= 255;

    /// <summary>
    /// A CoAP response code 4.00 to 5.05 written <c>c.dd</c> (RFC 7252 section 3; 4.00 to 4.31 and
    /// 5.00 to 5.05), and an optional diagnostic text.
    /// </summary>
    private static bool IsCoapResponseCode(string reply)
    {
        var space = reply.IndexOf(' ', StringComparison.Ordinal);
        var code = space < 0 ? reply : reply[..space];
        return code.Length == 4
            && code[1] == '.'
            && space != reply.Length - 1
            && int.TryParse(code.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var detail)
            && IsCoapErrorClassDetail(code[0], detail);
    }

    /// <summary>A CoAP error class and detail: 4 with 00 to 31, or 5 with 00 to 05.</summary>
    private static bool IsCoapErrorClassDetail(char codeClass, int detail) =>
        (codeClass == '4' && detail <= 31) || (codeClass == '5' && detail <= 5);

    /// <summary>A JSON-RPC error code, a whole number with an optional sign, and a message.</summary>
    private static bool IsJsonRpcError(string reply)
    {
        var space = reply.IndexOf(' ', StringComparison.Ordinal);
        return space > 0
            && space < reply.Length - 1
            && int.TryParse(reply.AsSpan(0, space), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
    }

    /// <summary>Eight hex digits whose severity bits say error (0xC0000000 and up).</summary>
    private static bool IsNtStatusError(string reply) =>
        reply.Length == 8
        && uint.TryParse(reply, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var status)
        && status >= 0xC0000000;

    /// <summary>Splits a reply at its first space into a decimal code and the text after it (null when no space).</summary>
    private static bool TrySplitCode(string reply, out int code, out string? text)
    {
        var space = reply.IndexOf(' ', StringComparison.Ordinal);
        text = space < 0 ? null : reply[(space + 1)..];
        return int.TryParse(space < 0 ? reply : reply[..space], NumberStyles.None, CultureInfo.InvariantCulture, out code);
    }
}
