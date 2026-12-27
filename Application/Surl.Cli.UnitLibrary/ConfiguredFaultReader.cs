using System.Collections.Frozen;
using System.Globalization;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads one <c>--fault &lt;kind&gt;[;&lt;key&gt;=&lt;value&gt;]...</c> argument (ADR-0124 decision 4) into a
/// <see cref="ConfiguredFault"/>: the item by <see cref="Shape"/> (ADR-0101 decision 3, with its
/// bounds and refusals), then the kind, the keys the kind allows, its required key, each number's
/// range, the stage, the scope and an <c>error</c> rule's reply checked against its scheme's error
/// shape. Every refusal follows <c>option &lt;name&gt;: </c> and never holds a value but a kind or scheme.
/// </summary>
internal static class ConfiguredFaultReader
{
    /// <summary>The most fault rules one instance holds (ADR-0124 decision 4).</summary>
    public const int MaxRules = 256;

    /// <summary>A <c>--fault</c> past <see cref="MaxRules"/>.</summary>
    public const string TooManyRules = "more than 256 fault rules";

    /// <summary><c>stage</c> given a word other than <c>accept</c> or <c>command</c>.</summary>
    public const string StageIsAcceptOrCommand = "key stage must be accept or command";

    /// <summary>A <c>listener</c> that is not a listen URL surl can serve.</summary>
    public const string ListenerIsNotAListenUrl = "key listener is not a listen URL";

    /// <summary><c>listener</c> and <c>scheme</c> together: a listener already names its scheme.</summary>
    public const string ListenerWithScheme = "key listener cannot be given with key scheme";

    /// <summary><c>after-bytes=0</c> with <c>stage=command</c>, which would cut after nothing: that is a drop with no <c>after-bytes</c>.</summary>
    public const string AfterBytesAtCommandIsOneOrMore = "key after-bytes must be 1 or more with stage=command";

    /// <summary>The start of the refusal of a response cut that no server it names can make (ADR-0141, amendment 6).</summary>
    public const string CutsOnlyHttp = "key after-bytes with stage=command cuts only http and https responses";

    /// <summary><c>close=graceful</c> on a response cut, which HTTP/2 and HTTP/3 cannot make on one stream.</summary>
    public const string GracefulCloseAtCommand = "key close=graceful cannot be given with stage=command";

    /// <summary><c>after-received-bytes</c> with <c>after-bytes</c> (ADR-0221 decision 9).</summary>
    public const string AfterReceivedBytesWithAfterBytes = "key after-received-bytes cannot be given with key after-bytes";

    /// <summary>An <c>error</c> rule naming neither a scheme nor a listener, so its reply has no shape.</summary>
    public const string ErrorNeedsSchemeOrListener = "kind error needs key scheme or key listener";

    /// <summary><c>close</c> given a word other than <c>reset</c> or <c>graceful</c>.</summary>
    public const string CloseIsResetOrGraceful = "key close must be reset or graceful";

    /// <summary><c>close=graceful</c> without <c>after-bytes</c> above 0: a graceful close before any byte has no meaning.</summary>
    public const string GracefulCloseNeedsAfterBytes = "key close needs key after-bytes";

    private const string CloseKey = "close";
    private const string ListenerKey = "listener";
    private const string SchemeKey = "scheme";
    private const string AccountKey = "account";
    private const string PathKey = "path";
    private const string CommandKey = "command";
    private const string StageKey = "stage";
    private const string MillisecondsKey = "ms";
    private const string AfterBytesKey = "after-bytes";
    private const string AfterReceivedBytesKey = "after-received-bytes";
    private const string ReplyKey = "reply";
    private const string BodyKey = "body";
    private const string TimesKey = "times";

    private static readonly string[] ScopeKeys = [ListenerKey, SchemeKey, AccountKey, PathKey, TimesKey];

    /// <summary>The keys known only at a command, which a delay or drop at accept cannot match.</summary>
    private static readonly string[] KeysUnknownAtAccept = [AccountKey, PathKey, CommandKey];

    private static readonly FrozenDictionary<string, KindRule> KindsByWord = new Dictionary<string, KindRule>(StringComparer.Ordinal)
    {
        ["delay"] = new(FaultKind.Delay, [CommandKey, StageKey, MillisecondsKey], MillisecondsKey),
        ["drop"] = new(FaultKind.Drop, [CommandKey, StageKey, AfterBytesKey, AfterReceivedBytesKey, CloseKey], null),
        ["error"] = new(FaultKind.Error, [CommandKey, ReplyKey, BodyKey], ReplyKey),
        ["out-of-space"] = new(FaultKind.OutOfSpace, [], null),
        ["refuse-login"] = new(FaultKind.RefuseLogin, [], null),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FaultKind[] NoStoreWrite = [FaultKind.OutOfSpace];
    private static readonly FaultKind[] NoLogin = [FaultKind.RefuseLogin];
    private static readonly FaultKind[] NoLoginAndNoStoreWrite = [FaultKind.RefuseLogin, FaultKind.OutOfSpace];
    private static readonly FaultKind[] NoLoginAndNoReply = [FaultKind.RefuseLogin, FaultKind.Error];

    /// <summary>
    /// The kinds a scheme never applies, so a rule for it is refused rather than silently never matching. One row per
    /// scheme; a new scheme adds a row here, nothing else (BL-2875 checked each registered scheme against its server).
    /// <c>delay</c> and <c>drop</c> are applied for every scheme by the serving engine at accept, and <c>error</c> by
    /// every scheme's server at a command, so no row holds them. <c>out-of-space</c> is asked only by the content,
    /// mail and message stores, Redis's keyspace and memcached's items, so a server that writes to none of them has it: DICT, Gopher,
    /// LDAP, POP3 (which only removes), WebSocket, XMPP, DNS, gRPC, SignalR, Socket.IO, WebTransport, MASQUE
    /// (ADR-0216 decision 6), both proxies, SOCKS and Telnet. <c>refuse-login</c> is asked only where a login names an
    /// account, so a server with no login (DICT, Gopher, TFTP, Telnet, plain CoAP) or whose login names none (SOCKS4)
    /// never asks; <c>gophers</c> and <c>dns</c> keep it, as TLS-SRP and DNS over HTTPS can judge a login. Syslog
    /// has no login and no reply, so it refuses <c>refuse-login</c> and <c>error</c> (ADR-0232 decision 9).
    /// </summary>
    private static readonly FrozenDictionary<string, FaultKind[]> KindsRefusedByScheme = new Dictionary<string, FaultKind[]>(StringComparer.Ordinal)
    {
        ["coap"] = NoLogin,
        ["dict"] = NoLoginAndNoStoreWrite,
        ["dns"] = NoStoreWrite,
        ["gopher"] = NoLoginAndNoStoreWrite,
        ["gophers"] = NoStoreWrite,
        ["grpc"] = NoStoreWrite,
        ["grpcs"] = NoStoreWrite,
        ["http-proxy"] = NoStoreWrite,
        ["https-proxy"] = NoStoreWrite,
        ["ldap"] = NoStoreWrite,
        ["ldaps"] = NoStoreWrite,
        ["masque"] = NoStoreWrite,
        ["pop3"] = NoStoreWrite,
        ["pop3s"] = NoStoreWrite,
        ["signalr"] = NoStoreWrite,
        ["signalrs"] = NoStoreWrite,
        ["socketio"] = NoStoreWrite,
        ["socketios"] = NoStoreWrite,
        ["socks4"] = NoLoginAndNoStoreWrite,
        ["socks4a"] = NoLoginAndNoStoreWrite,
        ["socks5"] = NoStoreWrite,
        ["socks5h"] = NoStoreWrite,
        ["syslog"] = NoLoginAndNoReply,
        ["syslogs"] = NoLoginAndNoReply,
        ["telnet"] = NoLoginAndNoStoreWrite,
        ["tftp"] = NoLogin,
        ["webtransport"] = NoStoreWrite,
        ["ws"] = NoStoreWrite,
        ["wss"] = NoStoreWrite,
        ["wireguard"] = NoStoreWrite,
        ["xmpp"] = NoStoreWrite,
        ["xmpps"] = NoStoreWrite,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The <c>--fault</c> item: a kind, then any of the thirteen keys, each with one value.</summary>
    public static readonly ConfigurationItemShape Shape = new(
        "<kind>[;<key>=<value>]",
        null,
        ConfigurationItemValueKind.None,
        new[] { ListenerKey, SchemeKey, AccountKey, PathKey, CommandKey, StageKey, MillisecondsKey, AfterBytesKey, AfterReceivedBytesKey, CloseKey, ReplyKey, BodyKey, TimesKey }
            .ToDictionary(key => key, _ => ConfigurationItemAttributeKind.Value, StringComparer.Ordinal),
        []);

    /// <summary><see cref="Read"/> with the item's argument type (ADR-0046 decision 6).</summary>
    public static readonly OptionArgumentReading<ConfiguredFault> Reading = new(Read, Shape.Reading.Type);

    /// <summary>A head that names no fault kind.</summary>
    /// <param name="kind">The head, decoded.</param>
    /// <returns><c>unknown kind &lt;kind&gt;</c>.</returns>
    public static string UnknownKind(string kind) => $"unknown kind {kind}";

    /// <summary>A key the item knows that the kind does not take.</summary>
    /// <param name="key">The key, lower-cased.</param>
    /// <param name="kind">The kind's word.</param>
    /// <returns><c>key &lt;key&gt; does not apply to &lt;kind&gt;</c>.</returns>
    public static string KeyDoesNotApply(string key, string kind) => $"key {key} does not apply to {kind}";

    /// <summary>A kind's required key missing.</summary>
    /// <param name="kind">The kind's word.</param>
    /// <param name="key">The required key.</param>
    /// <returns><c>kind &lt;kind&gt; needs key &lt;key&gt;</c>.</returns>
    public static string KindNeedsKey(string kind, string key) => $"kind {kind} needs key {key}";

    /// <summary>A number that is not decimal digits in its key's range.</summary>
    /// <param name="key">The key.</param>
    /// <param name="lowest">The smallest value allowed.</param>
    /// <param name="highest">The largest value allowed.</param>
    /// <returns><c>key &lt;key&gt; must be a whole number from &lt;lowest&gt; to &lt;highest&gt;</c>.</returns>
    public static string NumberOutOfRange(string key, long lowest, long highest) =>
        string.Create(CultureInfo.InvariantCulture, $"key {key} must be a whole number from {lowest} to {highest}");

    /// <summary>A <c>scheme</c> surl has no server for (ADR-0101 decision 5 row 10).</summary>
    /// <param name="scheme">The scheme, lower-cased.</param>
    /// <returns><c>unknown scheme &lt;scheme&gt;</c>.</returns>
    public static string UnknownScheme(string scheme) => $"unknown scheme {scheme}";

    /// <summary>A scope key a delay or drop at accept cannot match, because it is not known yet.</summary>
    /// <param name="key">The key.</param>
    /// <returns><c>key &lt;key&gt; cannot be given at stage accept</c>.</returns>
    public static string KeyUnknownAtAccept(string key) => $"key {key} cannot be given at stage accept";

    /// <summary>A <c>reply</c> that does not fit its scheme's error shape.</summary>
    /// <param name="scheme">The scheme, lower-cased.</param>
    /// <returns><c>key reply does not fit the &lt;scheme&gt; error shape</c>.</returns>
    public static string ReplyDoesNotFit(string scheme) => $"key reply does not fit the {scheme} error shape";

    /// <summary>Reads one <c>--fault</c> argument.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The rule, when accepted; a bare rule of its kind (or a delay) otherwise.</param>
    /// <returns>The refusal reason after <c>option &lt;name&gt;: </c>, or <see langword="null"/>.</returns>
    public static string? Read(string argument, out ConfiguredFault value)
    {
        value = new(FaultKind.Delay);
        var failure = ConfigurationItemReader.Read(Shape, argument, out var item);
        if (failure is not null)
        {
            return failure;
        }

        var word = item.Name.ToLowerInvariant();
        if (!KindsByWord.TryGetValue(word, out var kind))
        {
            return UnknownKind(item.Name);
        }

        var values = item.Values;
        value = new(kind.Kind);
        return RefuseKeys(word, kind, values) ?? ReadFault(values, ref value) ?? RefuseKindForScheme(word, value);
    }

    /// <summary>A kind the rule's scheme (or its listener's) never applies, so the rule could never match (BL-2868).</summary>
    /// <param name="kind">The kind's word.</param>
    /// <param name="scheme">The scheme, lower-cased.</param>
    /// <returns><c>kind &lt;kind&gt; does not apply to scheme &lt;scheme&gt;</c>.</returns>
    public static string KindDoesNotApplyToScheme(string kind, string scheme) => $"kind {kind} does not apply to scheme {scheme}";

    /// <summary>Refuses a kind the scheme never applies, by <see cref="KindsRefusedByScheme"/>.</summary>
    private static string? RefuseKindForScheme(string word, ConfiguredFault fault) =>
        ReplySchemeOf(fault) is string scheme && IsKindRefused(scheme, fault.Kind)
            ? KindDoesNotApplyToScheme(word, scheme)
            : null;

    private static bool IsKindRefused(string scheme, FaultKind kind) =>
        KindsRefusedByScheme.TryGetValue(scheme, out var refused) && refused.Contains(kind);

    /// <summary>Refuses the first key the kind does not take, then its required key missing.</summary>
    private static string? RefuseKeys(string word, KindRule kind, IReadOnlyDictionary<string, string> values)
    {
        var foreign = values.Keys.FirstOrDefault(key => !ScopeKeys.Contains(key) && !kind.OwnKeys.Contains(key));
        if (foreign is not null)
        {
            return KeyDoesNotApply(foreign, word);
        }

        return kind.RequiredKey is string required && !values.ContainsKey(required) ? KindNeedsKey(word, required) : null;
    }

    private static string? ReadFault(IReadOnlyDictionary<string, string> values, ref ConfiguredFault fault)
    {
        var failure = ReadNumbers(values, ref fault) ?? ReadStage(values, ref fault) ?? ReadScope(values, ref fault);
        return failure ?? RefuseStageScope(values, fault) ?? ReadClose(values, ref fault) ?? ReadReply(values, ref fault);
    }

    /// <summary>Reads a drop's <c>close</c>: reset or graceful, and graceful only after a byte count above 0 (ADR-0188).</summary>
    private static string? ReadClose(IReadOnlyDictionary<string, string> values, ref ConfiguredFault fault)
    {
        if (!values.TryGetValue(CloseKey, out var text))
        {
            return null;
        }

        FaultClose? close = text.ToLowerInvariant() switch
        {
            "reset" => FaultClose.Reset,
            "graceful" => FaultClose.Graceful,
            _ => null,
        };
        fault = fault with { Close = close };
        if (close is null)
        {
            return CloseIsResetOrGraceful;
        }

        return close == FaultClose.Graceful ? RefuseGracefulClose(fault) : null;
    }

    private static string? RefuseGracefulClose(ConfiguredFault fault)
    {
        if (fault.AfterBytes is not > 0)
        {
            return GracefulCloseNeedsAfterBytes;
        }

        return fault.Stage == FaultStage.Command ? GracefulCloseAtCommand : null;
    }

    private static string? ReadNumbers(IReadOnlyDictionary<string, string> values, ref ConfiguredFault fault)
    {
        var millisecondsFailure = ReadNumber(values, MillisecondsKey, 0, 600000, out var milliseconds);
        var afterBytesFailure = ReadNumber(values, AfterBytesKey, 0, int.MaxValue, out var afterBytes);
        var receivedFailure = ReadNumber(values, AfterReceivedBytesKey, 0, int.MaxValue, out var afterReceivedBytes);
        var timesFailure = ReadNumber(values, TimesKey, 1, 1000000, out var times);
        var failure = millisecondsFailure ?? afterBytesFailure ?? receivedFailure ?? timesFailure;
        fault = fault with
        {
            DelayMilliseconds = (int?)milliseconds,
            AfterBytes = afterBytes,
            AfterReceivedBytes = afterReceivedBytes,
            Times = (int?)times,
        };
        return failure;
    }

    private static string? ReadNumber(IReadOnlyDictionary<string, string> values, string key, long lowest, long highest, out long? number)
    {
        number = null;
        if (!values.TryGetValue(key, out var text))
        {
            return null;
        }

        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var read) || read < lowest || read > highest)
        {
            return NumberOutOfRange(key, lowest, highest);
        }

        number = read;
        return null;
    }

    private static string? ReadStage(IReadOnlyDictionary<string, string> values, ref ConfiguredFault fault)
    {
        if (!values.TryGetValue(StageKey, out var text))
        {
            return null;
        }

        FaultStage? stage = text.ToLowerInvariant() switch
        {
            "accept" => FaultStage.Accept,
            "command" => FaultStage.Command,
            _ => null,
        };
        fault = fault with { Stage = stage };
        return stage is null ? StageIsAcceptOrCommand : null;
    }

    /// <summary>Reads the scheme and listener, which must name a scheme surl serves and not come together, and the other scopes.</summary>
    private static string? ReadScope(IReadOnlyDictionary<string, string> values, ref ConfiguredFault fault)
    {
        var scheme = values.GetValueOrDefault(SchemeKey)?.ToLowerInvariant();
        var listener = values.GetValueOrDefault(ListenerKey);
        fault = fault with
        {
            Scheme = scheme,
            Listener = listener,
            Account = values.GetValueOrDefault(AccountKey),
            Path = values.GetValueOrDefault(PathKey),
            Command = values.GetValueOrDefault(CommandKey),
        };
        if (scheme is not null && !IsServedScheme(scheme))
        {
            return UnknownScheme(scheme);
        }

        if (listener is not null && !ListenUrlParser.Parse(listener, ExtendedSchemeDefaultPorts.Schemes).Succeeded)
        {
            return ListenerIsNotAListenUrl;
        }

        return scheme is not null && listener is not null ? ListenerWithScheme : null;
    }

    // The two schemes the HTTP and HTTPS proxy's command-stage point carries (ADR-0160 decision 2); they are
    // not URL schemes a client connects with, so no default port names them.
    private static bool IsServedScheme(string scheme) =>
        scheme is "http-proxy" or "https-proxy" || SchemeDefaultPorts.TryGetDefaultPort(scheme, out _) || ExtendedSchemeDefaultPorts.TryGetDefaultPort(scheme, out _);

    /// <summary>
    /// Refuses what the stage cannot match: an account, path or command on a delay or drop at accept,
    /// where none is known yet, and at command a response cut no server can make.
    /// </summary>
    private static string? RefuseStageScope(IReadOnlyDictionary<string, string> values, ConfiguredFault fault)
    {
        if (fault.Kind is not (FaultKind.Delay or FaultKind.Drop))
        {
            return null;
        }

        if (fault.AfterReceivedBytes is not null)
        {
            return RefuseAfterReceivedBytes(fault);
        }

        if (fault.Stage == FaultStage.Command)
        {
            return RefuseResponseCut(fault);
        }

        var unknown = KeysUnknownAtAccept.FirstOrDefault(values.ContainsKey);
        return unknown is null ? null : KeyUnknownAtAccept(unknown);
    }

    /// <summary>Whether <paramref name="scheme"/>'s server cuts a response part way: <c>http</c> and <c>https</c> alone.</summary>
    /// <param name="scheme">The scheme, lower-cased.</param>
    /// <returns><see langword="true"/> for <c>http</c> and <c>https</c>.</returns>
    public static bool CutsResponsesOf(string scheme) => scheme is "http" or "https";

    // At command, after-bytes cuts a response: 1 byte or more, and only where the rule's scheme or listener can.
    private static string? RefuseResponseCut(ConfiguredFault fault)
    {
        if (fault.AfterBytes is null)
        {
            return null;
        }

        if (fault.AfterBytes == 0)
        {
            return AfterBytesAtCommandIsOneOrMore;
        }

        var scheme = ReplySchemeOf(fault);

        return scheme is null || CutsResponsesOf(scheme) ? null : $"{CutsOnlyHttp}, not scheme {scheme}";
    }

    // after-received-bytes implies the command stage, so it takes the command-stage scope keys and no accept stage.
    private static string? RefuseAfterReceivedBytes(ConfiguredFault fault)
    {
        if (fault.AfterBytes is not null)
        {
            return AfterReceivedBytesWithAfterBytes;
        }

        return fault.Stage == FaultStage.Accept ? KeyUnknownAtAccept(AfterReceivedBytesKey) : null;
    }

    /// <summary>Reads an <c>error</c> rule's reply, which must fit the error shape of its scheme or its listener's.</summary>
    private static string? ReadReply(IReadOnlyDictionary<string, string> values, ref ConfiguredFault fault)
    {
        if (fault.Kind != FaultKind.Error)
        {
            return null;
        }

        var reply = values[ReplyKey];
        fault = fault with { Reply = reply, Body = values.GetValueOrDefault(BodyKey) };
        var scheme = ReplySchemeOf(fault);
        if (scheme is null)
        {
            return ErrorNeedsSchemeOrListener;
        }

        // A scheme with no reply at all has no shape to fit: RefuseKindForScheme refuses the rule.
        return IsKindRefused(scheme, fault.Kind) || FaultReplyShapes.Fits(scheme, reply) ? null : ReplyDoesNotFit(scheme);
    }

    /// <summary>The scheme whose error shape a reply must fit: the rule's own, else its listener's, else null.</summary>
    private static string? ReplySchemeOf(ConfiguredFault fault) =>
        fault.Scheme ?? (fault.Listener is string listener ? ListenUrlParser.Parse(listener, ExtendedSchemeDefaultPorts.Schemes).ListenUrl!.Scheme : null);

    /// <summary>One kind's word table row: the kind, the keys it takes besides the scope keys, and the key it needs.</summary>
    private sealed record KindRule(FaultKind Kind, string[] OwnKeys, string? RequiredKey);
}
