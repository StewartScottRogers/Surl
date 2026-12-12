using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// Reads the Oblivious HTTP options (<c>--ohttp-gateway</c>, <c>--ohttp-relay</c>, <c>--ohttp-key</c>, <c>--ohttp-seed</c> and
/// <c>--ohttp-relay-insecure</c>) and checks them with each other by ADR-0215 decisions 3, 4, 7 and 8 and amendment 2. Every refusal is
/// <see cref="SurlExitCode.FailedInit"/> and none echoes a key, a key file's path or a seed: a reason is a fixed text.
/// </summary>
internal static class ObliviousHttpOptionReader
{
    /// <summary>The long name of the repeatable option that names a relay.</summary>
    public const string RelayLongName = "ohttp-relay";

    /// <summary>The most <c>--ohttp-relay</c> options one run holds (ADR-0215 decision 4).</summary>
    public const int MaxRelays = 16;

    /// <summary>RFC 9540 section 5's well-known gateway path, which a gateway also answers at.</summary>
    public const string WellKnownGatewayPath = "/.well-known/ohttp-gateway";

    /// <summary>The reason a <c>--ohttp-gateway</c>, <c>--ohttp-key</c> or <c>--ohttp-seed</c> given a second time is refused.</summary>
    public const string GivenTwice = "was given twice";

    /// <summary>A gateway or relay path that is not a plain absolute path.</summary>
    public const string BadPath = "must be an absolute path of at most 256 printable characters, with no ?, #, space, backslash or .. segment";

    /// <summary>A <c>--ohttp-relay</c> that is not <c>path=URL</c>.</summary>
    public const string NotPathEqualsUrl = "must be <path>=<gateway URL>, such as /relay=http://127.0.0.1:8081/gateway";

    /// <summary>A gateway URL that is not an <c>http</c> or <c>https</c> URL with a host and a plain path.</summary>
    public const string BadGatewayUrl =
        "the gateway URL must be http or https with a host, an optional port 1 to 65535 and an absolute path, and no user name, password, query or fragment";

    /// <summary>A <c>--ohttp-relay</c> past the limit.</summary>
    public const string TooManyRelays = "no more than 16 relays";

    /// <summary>A <c>--ohttp-relay</c> whose path an earlier relay already answers at.</summary>
    public const string RelayPathRepeated = "the relay path is already another --ohttp-relay's";

    /// <summary>A refusal text: a relay at the gateway's own path would forward to itself.</summary>
    public const string RelayIsTheGateway = "(2) --ohttp-relay: a relay path cannot be the --ohttp-gateway path or its well-known path";

    /// <summary>A refusal text: <c>--ohttp-key</c> without the gateway.</summary>
    public const string KeyNeedsGateway = "(2) --ohttp-key: needs --ohttp-gateway";

    /// <summary>A refusal text: <c>--ohttp-seed</c> without the gateway.</summary>
    public const string SeedNeedsGateway = "(2) --ohttp-seed: needs --ohttp-gateway";

    /// <summary>A refusal text: <c>--ohttp-relay-insecure</c> with no relay to an <c>https</c> gateway.</summary>
    public const string InsecureNeedsHttpsRelay = "(2) --ohttp-relay-insecure: needs an --ohttp-relay whose gateway URL is https";

    private const int MaxPathLength = 256;

    private const string HttpScheme = "http";

    private const string HttpsScheme = "https";

    private const string SchemeSeparator = "://";

    /// <summary><see cref="ReadGatewayPath"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<string> GatewayPath = new(
        ReadGatewayPath,
        new("path", "an absolute path of at most 256 printable characters, with no ?, #, space, backslash or .. segment"));

    /// <summary><see cref="ReadRelay"/> with its argument type.</summary>
    public static readonly OptionArgumentReading<ObliviousRelayDefinition> Relay = new(
        ReadRelay,
        new("path=URL", "a relay path, =, then an http or https gateway URL with a host, an optional port and an absolute path, such as /relay=http://127.0.0.1:8081/gateway"));

    /// <summary>The long names of the options that take a value and may be given once.</summary>
    /// <param name="longName">The option's long name without <c>--</c>.</param>
    /// <returns><see langword="true"/> for <c>ohttp-gateway</c>, <c>ohttp-key</c> and <c>ohttp-seed</c>.</returns>
    public static bool IsGivenOnce(string longName) => longName is "ohttp-gateway" or "ohttp-key" or "ohttp-seed";

    /// <summary>Reads the path of <c>--ohttp-gateway</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The path, as given.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadGatewayPath(string argument, out string value)
    {
        value = argument;

        return IsPlainAbsolutePath(argument) ? null : BadPath;
    }

    /// <summary>Reads <c>--ohttp-relay</c>: <c>&lt;path&gt;=&lt;gateway URL&gt;</c>.</summary>
    /// <param name="argument">The argument as given.</param>
    /// <param name="value">The relay, when the argument is accepted.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? ReadRelay(string argument, out ObliviousRelayDefinition value)
    {
        value = new ObliviousRelayDefinition(string.Empty, false, string.Empty, 0, string.Empty);
        var separator = argument.IndexOf('=', StringComparison.Ordinal);
        if (separator < 0)
        {
            return NotPathEqualsUrl;
        }

        var relayPath = argument[..separator];
        if (!IsPlainAbsolutePath(relayPath))
        {
            return BadPath;
        }

        return TryReadGatewayUrl(argument[(separator + 1)..], out var gateway)
            ? Accept(relayPath, gateway, out value)
            : BadGatewayUrl;
    }

    /// <summary>Finds why the newest <c>--ohttp-relay</c> is refused: past the limit, or at an earlier relay's path.</summary>
    /// <param name="relays">Every relay read so far, in command-line order, the newest last.</param>
    /// <returns>The refusal reason, or <see langword="null"/>.</returns>
    public static string? RefuseLatest(IReadOnlyList<ObliviousRelayDefinition> relays)
    {
        ArgumentNullException.ThrowIfNull(relays);
        if (relays.Count > MaxRelays)
        {
            return TooManyRelays;
        }

        var latest = relays[^1].RelayPath;

        return relays.Take(relays.Count - 1).Any(earlier => earlier.RelayPath == latest) ? RelayPathRepeated : null;
    }

    /// <summary>
    /// Refuses, in this order: a relay at the gateway's path (or its well-known path), a key or a seed without <c>--ohttp-gateway</c>, and
    /// <c>--ohttp-relay-insecure</c> with no <c>https</c> relay.
    /// </summary>
    /// <param name="commandLine">The command line once it is read.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public static CommandLineFailure? RefuseCombination(SurlCommandLine commandLine)
    {
        var reason = FindReason(commandLine);

        return reason is null ? null : new CommandLineFailure(SurlExitCode.FailedInit, reason);
    }

    private static string? FindReason(SurlCommandLine commandLine)
    {
        var gateway = commandLine.OhttpGatewayPath;
        if (gateway is null)
        {
            return commandLine.OhttpKeyFile is not null ? KeyNeedsGateway
                : commandLine.OhttpSeed is not null ? SeedNeedsGateway
                : FindRelayReason(commandLine);
        }

        return commandLine.OhttpRelays.Any(relay => relay.RelayPath == gateway || relay.RelayPath == WellKnownGatewayPath)
            ? RelayIsTheGateway
            : FindRelayReason(commandLine);
    }

    private static string? FindRelayReason(SurlCommandLine commandLine) =>
        commandLine.OhttpRelayInsecure && !commandLine.OhttpRelays.Any(relay => relay.GatewayIsSecure) ? InsecureNeedsHttpsRelay : null;

    private static string? Accept(string relayPath, ParsedGateway gateway, out ObliviousRelayDefinition value)
    {
        value = new ObliviousRelayDefinition(relayPath, gateway.IsSecure, gateway.Host, gateway.Port, gateway.Path);

        return null;
    }

    private static bool TryReadGatewayUrl(string url, out ParsedGateway gateway)
    {
        gateway = default;
        var isSecure = url.StartsWith(HttpsScheme + SchemeSeparator, StringComparison.OrdinalIgnoreCase);
        if (!isSecure && !url.StartsWith(HttpScheme + SchemeSeparator, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var afterScheme = url[(url.IndexOf(SchemeSeparator, StringComparison.Ordinal) + SchemeSeparator.Length)..];
        var pathStart = afterScheme.IndexOfAny(['/', '?', '#']);
        var authority = pathStart < 0 ? afterScheme : afterScheme[..pathStart];
        var path = pathStart < 0 ? "/" : afterScheme[pathStart..];
        if (!IsPlainAbsolutePath(path) || !TryReadAuthority(isSecure ? HttpsScheme : HttpScheme, authority, out var host, out var port))
        {
            return false;
        }

        gateway = new ParsedGateway(isSecure, host, port, path);

        return true;
    }

    // The host and the port (the scheme's own when none is given) of a URL's authority, which may hold neither a user name nor a password.
    private static bool TryReadAuthority(string scheme, string authority, out string host, out int port)
    {
        host = string.Empty;
        port = 0;
        if (authority.Contains('@', StringComparison.Ordinal)
            || !Uri.TryCreate($"{scheme}{SchemeSeparator}{authority}", UriKind.Absolute, out var uri)
            || uri.Port < 1)
        {
            return false;
        }

        host = uri.DnsSafeHost;
        port = uri.Port;

        return true;
    }
    private static bool IsPlainAbsolutePath(string path) =>
        path.Length is >= 1 and <= MaxPathLength
        && path[0] == '/'
        && path.All(character => character is > ' ' and < '\u007f')
        && path.IndexOfAny(['?', '#', '\\']) < 0
        && !path.Split('/').Contains("..", StringComparer.Ordinal);

    private readonly record struct ParsedGateway(bool IsSecure, string Host, int Port, string Path);
}
