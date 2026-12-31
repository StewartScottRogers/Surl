using System.Globalization;
using System.Security.Authentication;
using Surl.Cli;
using Surl.Composition;
using Surl.Extended.Protocol.Memcached;
using Surl.Extended.Protocol.Redis;
using Surl.Output;

namespace Surl.Api;

/// <summary>
/// Turns <see cref="SurlServerOptions"/> into <c>surl</c>'s own words and parses them as
/// <c>surl</c> does (ADR-0099, decision 4): each listen URL, then each property that differs from
/// its default as the option it names, then each <see cref="SurlServerOptions.ConfigFiles"/> entry as
/// <c>--config</c>, then <see cref="SurlServerOptions.AdditionalArguments"/>. The last single-valued option wins;
/// repeatable ones add up.
/// </summary>
internal static class SurlServerArguments
{
    // The keyspace's databases are numbered 0 to 15, as Redis numbers them by default.
    private const int HighestRedisDatabase = 15;

    // The longest key memcached's protocol takes.
    private const int LongestMemcachedKeyByteCount = 250;

    /// <summary>
    /// Throws for options no start can be made from: nothing that could name a listen URL (ListenUrls, ConfigFiles and AdditionalArguments all empty), a null word, a data directory
    /// together with in-memory files, an in-memory file path that is not a plain relative path, or a start-time seed
    /// no store could be asked for (<see cref="SurlServerOptions.RedisKeys"/>,
    /// <see cref="SurlServerOptions.MemcachedItems"/> and <see cref="SurlServerOptions.DnsZones"/> say which).
    /// </summary>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The options are misused.</exception>
    public static void ThrowIfMisused(SurlServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.ListenUrls.Count == 0 && options.ConfigFiles.Count == 0 && options.AdditionalArguments.Count == 0)
        {
            throw new ArgumentException("ListenUrls, ConfigFiles and AdditionalArguments are all empty, so nothing names a listen URL.", nameof(options));
        }

        ThrowIfHoldsNull(options);
        if (options.DataDirectory is not null && options.Files.Count > 0)
        {
            throw new ArgumentException("DataDirectory and Files cannot both be given.", nameof(options));
        }

        InMemoryFiles.ThrowIfMisused(options.Files);
        ThrowIfAuthenticationMisused(options);
        ThrowIfOAuth2Misused(options);
        ObliviousDohArguments.ThrowIfMisused(options);
        MasqueArguments.ThrowIfMisused(options);
        PrivacyPassArguments.ThrowIfMisused(options);
        ObliviousHttpArguments.ThrowIfMisused(options);
        WireGuardArguments.ThrowIfMisused(options);
        ThrowIfOtlpMisused(options);
        ResumableUploadArguments.ThrowIfMisused(options);
        CompressionDictionaryArguments.ThrowIfMisused(options);
        ThrowIfTlsVersionMisused(options.LowestTlsVersion, nameof(options.LowestTlsVersion));
        ThrowIfTlsVersionMisused(options.HighestTlsVersion, nameof(options.HighestTlsVersion));
        if (options.MaxRequestHeadBytes < 1)
        {
            throw new ArgumentException("MaxRequestHeadBytes must be at least 1.", nameof(options));
        }

        ThrowIfNegativeDuration(options.IdleTimeout, nameof(options.IdleTimeout));
        ThrowIfNegativeDuration(options.MaxTime, nameof(options.MaxTime));
        if (options.ShutdownGracePeriod is { Ticks: < 0 })
        {
            throw new ArgumentException("ShutdownGracePeriod may not be negative; TimeSpan.Zero cancels at once.", nameof(options));
        }

        ThrowIfRecordBoundNotPositive(options);
        if (options.HookTimeLimit < SurlServerOptions.MinHookTimeLimit || options.HookTimeLimit > SurlServerOptions.MaxHookTimeLimit)
        {
            throw new ArgumentException("HookTimeLimit must be from 1 millisecond to 30 seconds.", nameof(options));
        }

        ThrowIfRedisKeyMisused(options.RedisKeys);
        ThrowIfMemcachedItemMisused(options.MemcachedItems);
        ThrowIfDnsZoneMisused(options.DnsZones);
        SurlServerEventStreams.ThrowIfMisused(options.EventStreams);
    }

    private static void ThrowIfOtlpMisused(SurlServerOptions options)
    {
        if (options.OtlpPathPrefix is not { } prefix)
        {
            return;
        }

        if (!options.OtlpReceiver)
        {
            throw new ArgumentException("OtlpPathPrefix needs OtlpReceiver.", nameof(options));
        }

        if (OtlpReceiverOptionReader.ReadPrefix(prefix, out _) is { } reason)
        {
            throw new ArgumentException($"OtlpPathPrefix {reason}.", nameof(options));
        }
    }

    private static void ThrowIfRedisKeyMisused(IReadOnlyList<SurlRedisKey> keys)
    {
        if (keys.Any(key => key is null || key.Key.IsEmpty))
        {
            throw new ArgumentException("RedisKeys may not hold null or an empty key.", "options");
        }

        if (keys.Any(key => key.Database is < 0 or > HighestRedisDatabase))
        {
            throw new ArgumentException("A RedisKeys database must be from 0 to 15.", "options");
        }

        if (keys.Any(key => key.Expiry is { } expiry && IsOutsideSeedExpiry(expiry)))
        {
            throw new ArgumentException("A RedisKeys expiry must be from 1 millisecond to 365 days.", "options");
        }
    }

    private static bool IsOutsideSeedExpiry(TimeSpan expiry) =>
        expiry < TimeSpan.FromMilliseconds(1) || expiry > RedisKeyspace.MaxSeedExpiry;

    private static void ThrowIfMemcachedItemMisused(IReadOnlyList<SurlMemcachedSeed> items)
    {
        if (items.Any(item => item is null || IsNoMemcachedKey(item.Key.Span)))
        {
            throw new ArgumentException(
                "MemcachedItems may not hold null or a key that is not 1 to 250 bytes with no space, carriage return or line feed.", "options");
        }

        if (items.Any(item => item.Value.Length > MemcachedItems.LargestValueByteCount))
        {
            throw new ArgumentException($"A MemcachedItems value holds at most {MemcachedItems.LargestValueByteCount} bytes.", "options");
        }

        if (items.Any(item => item.Expiry is { } expiry && IsOutsideMemcachedSeedExpiry(expiry)))
        {
            throw new ArgumentException("A MemcachedItems expiry must be from 1 millisecond to 365 days.", "options");
        }
    }

    private static bool IsNoMemcachedKey(ReadOnlySpan<byte> key) =>
        key.Length is 0 or > LongestMemcachedKeyByteCount || key.IndexOfAny(" \r\n"u8) >= 0;

    private static bool IsOutsideMemcachedSeedExpiry(TimeSpan expiry) =>
        expiry < TimeSpan.FromMilliseconds(1) || expiry > MemcachedItems.MaxSeedExpiry;

    private static void ThrowIfDnsZoneMisused(IReadOnlyList<SurlDnsZone> zones)
    {
        if (zones.Any(zone => zone?.Apex is null || zone.ZoneFileText is null))
        {
            throw new ArgumentException("DnsZones may not hold null, a null apex or a null zone-file text.", "options");
        }
    }

    private static void ThrowIfHoldsNull(SurlServerOptions options)
    {
        if (options.ListenUrls.Contains(null!) || options.AdditionalArguments.Contains(null!) || options.Faults.Contains(null!)
            || options.ProtocolServers.Contains(null!) || options.Stores.Contains(null!))
        {
            throw new ArgumentException("ListenUrls, AdditionalArguments, Faults, ProtocolServers and Stores may not hold null.", nameof(options));
        }

        if (ItemLists(options).Any(items => items.Contains(null!)))
        {
            throw new ArgumentException(
                "Groups, the mail, share, bucket, topic and queue item lists, Cookies, ResponseHeaders, AcceptClientHints, CriticalClientHints, ClientHintVariants, Seeds, ConfigFiles, TcpForwardingDestinations, DpopBind, DpopAlgorithms, WebSocketSubprotocols and WebSocketExtendedConnect may not hold null.", nameof(options));
        }

        if (options.ConfigFiles.Contains("-"))
        {
            throw new ArgumentException("ConfigFiles may not name '-': a test process's standard input is not its configuration.", nameof(options));
        }
    }

    private static IEnumerable<IEnumerable<string>> ItemLists(SurlServerOptions options) =>
    [
        options.Groups, options.MailDomains, options.Mailboxes, options.MailboxFiles, options.MailAliases,
        options.MailCatchAlls, options.SharedFolders, options.Shares, options.ShareAccess, options.Buckets,
        options.Topics, options.Queues, options.TopicMaps, options.TopicAccess, options.Cookies, options.ResponseHeaders, options.AcceptClientHints, options.CriticalClientHints, options.ClientHintVariants, options.Seeds, options.ConfigFiles, options.TcpForwardingDestinations,
        options.RequirePrivateTokenPaths, options.DpopBind, options.DpopAlgorithms, options.WebSocketSubprotocols, options.WebSocketExtendedConnect,
    ];

    private static void ThrowIfRecordBoundNotPositive(SurlServerOptions options)
    {
        if (options.MaxRecordedExchanges <= 0 || options.MaxRecordedBytesPerExchange <= 0 || options.MaxRecordedEvents <= 0)
        {
            throw new ArgumentException(
                "MaxRecordedExchanges, MaxRecordedBytesPerExchange and MaxRecordedEvents must be positive.", nameof(options));
        }
    }

    // A null word, or a user name --user would split at a colon inside it.
    private static void ThrowIfAuthenticationMisused(SurlServerOptions options)
    {
        if (options.Accounts.Any(account => account?.UserName is null || account.Password is null || account.UserName.Contains(':')))
        {
            throw new ArgumentException(
                "Accounts may not hold null, a null user name or password, or a user name with ':'.", nameof(options));
        }

        if (options.HostKeyFiles.Contains(null!) || options.AuthenticationMethods.Contains(null!))
        {
            throw new ArgumentException("HostKeyFiles and AuthenticationMethods may not hold null.", nameof(options));
        }
    }

    private static void ThrowIfTlsVersionMisused(SslProtocols? version, string propertyName)
    {
        if (version is { } value)
        {
            _ = TlsVersionNumber(value, propertyName);
        }
    }

#pragma warning disable SYSLIB0039 // Tls and Tls11 name the old versions on purpose: --tlsv1.0, --tlsv1.1 and --tls-max 1.0/1.1.
    private static string TlsVersionNumber(SslProtocols version, string propertyName) => version switch
    {
        SslProtocols.Tls => "1.0",
        SslProtocols.Tls11 => "1.1",
        SslProtocols.Tls12 => "1.2",
        SslProtocols.Tls13 => "1.3",
        _ => throw new ArgumentException($"{propertyName} must be Tls, Tls11, Tls12 or Tls13.", "options"),
    };
#pragma warning restore SYSLIB0039

    private static void ThrowIfNegativeDuration(TimeSpan? duration, string propertyName)
    {
        if (duration is { Ticks: < 0 } negative && negative != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentException(
                $"{propertyName} may not be negative; TimeSpan.Zero or Timeout.InfiniteTimeSpan is no limit.", "options");
        }
    }

    /// <summary>Composes the arguments <c>surl</c> would be given for <paramref name="options"/>.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The arguments, in order.</returns>
    public static IReadOnlyList<string> Compose(SurlServerOptions options) =>
        Compose(options, CustomProtocolServers.Of(options));

    /// <summary>
    /// Composes the arguments <c>surl</c> would be given for <paramref name="options"/>, less the listen URLs of
    /// <paramref name="custom"/>'s servers, and with any fault rule scoped to a custom scheme readable by <c>surl</c>.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="custom">The test's own protocol servers.</param>
    /// <returns>The arguments, in order.</returns>
    public static IReadOnlyList<string> Compose(SurlServerOptions options, CustomProtocolServers custom)
    {
        List<string> arguments = [.. custom.ListenUrlsToParse];
        if (options.DataDirectory is { } dataDirectory)
        {
            arguments.AddRange(["--directory", dataDirectory]);
        }

        AddFlag(arguments, options.AllowUploads, "--allow-uploads");
        AddFlag(arguments, options.ListDirectories, "--list-directories");
        AddFlag(arguments, options.WebDav, "--webdav");
        AddFlag(arguments, options.OtlpReceiver, "--otlp-receiver");
        AddValue(arguments, options.OtlpPathPrefix, "--otlp-path-prefix");
        ResumableUploadArguments.Add(arguments, options);
        AddFlag(arguments, options.FollowSymlinks, "--follow-symlinks");
        AddFlag(arguments, options.AllowPeerLinks, "--allow-peer-links");
        AddFlag(arguments, options.HaproxyProtocol, "--haproxy-protocol");
        AddFlag(arguments, options.ServeDotFiles, "--serve-dot-files");
        AddAuthentication(arguments, options);
        AddTls(arguments, options);
        AddValue(arguments, options.NamedPipe, "--named-pipe");
        AddValue(arguments, options.VmSocket, "--vm-socket");
        ObliviousDohArguments.Add(arguments, options);
        MasqueArguments.Add(arguments, options);
        PrivacyPassArguments.Add(arguments, options);
        ObliviousHttpArguments.Add(arguments, options);
        WireGuardArguments.Add(arguments, options);
        WebSocketArguments.Add(arguments, options);
        CompressionDictionaryArguments.Add(arguments, options);
        AddValue(arguments, options.ControlListenUrl, "--control");
        AddValue(arguments, options.ControlTokenFile, "--control-token-file");
        AddLimits(arguments, options);
        foreach (var fault in options.Faults)
        {
            arguments.AddRange(["--fault", custom.ToReadable(fault, nameof(options)).ToItem()]);
        }

        AddItems(arguments, "--group", options.Groups);
        AddItems(arguments, "--mail-domain", options.MailDomains);
        AddItems(arguments, "--mailbox", options.Mailboxes);
        AddItems(arguments, "--mailbox-file", options.MailboxFiles);
        AddItems(arguments, "--mail-alias", options.MailAliases);
        AddItems(arguments, "--mail-catch-all", options.MailCatchAlls);
        AddFlag(arguments, options.MailDeliveredTo, "--mail-delivered-to");
        AddItems(arguments, "--shared-folder", options.SharedFolders);
        AddItems(arguments, "--share", options.Shares);
        AddItems(arguments, "--share-access", options.ShareAccess);
        AddItems(arguments, "--bucket", options.Buckets);
        AddItems(arguments, "--topic", options.Topics);
        AddItems(arguments, "--queue", options.Queues);
        AddItems(arguments, "--topic-map", options.TopicMaps);
        AddItems(arguments, "--topic-access", options.TopicAccess);
        AddItems(arguments, "--set-cookie", options.Cookies);
        AddItems(arguments, "--add-header", options.ResponseHeaders);
        AddItems(arguments, "--accept-ch", options.AcceptClientHints);
        AddItems(arguments, "--critical-ch", options.CriticalClientHints);
        AddItems(arguments, "--vary", options.ClientHintVariants);
        AddOAuth2(arguments, options);
        AddItems(arguments, "--seed", options.Seeds);
        if (options.LogLevel != LogLevel.Info)
        {
            arguments.AddRange(["--log-level", options.LogLevel.ToString().ToLowerInvariant()]);
        }

        AddItems(arguments, "--config", options.ConfigFiles);
        arguments.AddRange(options.AdditionalArguments);
        return arguments;
    }

    /// <summary>
    /// Parses <paramref name="options"/>' arguments as <c>surl</c> parses them, with
    /// <paramref name="extendedSchemes"/>.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="extendedSchemes">The extended schemes served, none while the extended servers are off.</param>
    /// <returns>The command line to compose.</returns>
    /// <exception cref="SurlServerStartException"><c>surl</c> would refuse the command line.</exception>
    /// <exception cref="ArgumentException">The arguments ask for help, the version, a log file or a trace file.</exception>
    public static SurlCommandLine Parse(SurlServerOptions options, IReadOnlyCollection<string> extendedSchemes) =>
        Parse(options, extendedSchemes, null, CustomProtocolServers.Of(options));

    /// <summary>
    /// Parses <paramref name="options"/>' arguments as <c>surl</c> parses them, reading
    /// <see cref="SurlServerOptions.ConfigFiles"/> through <paramref name="readFile"/>, leaving
    /// <paramref name="custom"/>'s listen URLs to the composition and putting each fault rule's own listener and
    /// scheme back.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="extendedSchemes">The extended schemes served, none while the extended servers are off.</param>
    /// <param name="readFile">Reads a config file's bytes; null reads the disk.</param>
    /// <param name="custom">The test's own protocol servers.</param>
    /// <returns>The command line to compose.</returns>
    /// <exception cref="SurlServerStartException"><c>surl</c> would refuse the command line.</exception>
    /// <exception cref="ArgumentException">The arguments ask for help, the version, a log file or a trace file.</exception>
    public static SurlCommandLine Parse(
        SurlServerOptions options, IReadOnlyCollection<string> extendedSchemes, Func<string, byte[]>? readFile, CustomProtocolServers custom)
    {
        var configFiles = new ApiConfigFileSource(readFile);
        var parsed = CommandLineParser.Parse(Compose(options, custom), extendedSchemes, configFiles);
        return parsed.Outcome switch
        {
            CommandLineOutcome.Serve => WithCustomScopes(RefuseHostOwnedFiles(parsed.CommandLine!), options, custom),
            CommandLineOutcome.Refused => throw new SurlServerStartException(ToStartFailure(configFiles.WithReadFailureReason(parsed.Failure!))),
            _ => throw new ArgumentException(
                "--help, --aihelp, --manual and --version start no server.", nameof(options)),
        };
    }

    // The stand-in listen URL is not served, and each SurlServerOptions.Faults rule, read first, gets its own scope back.
    private static SurlCommandLine WithCustomScopes(SurlCommandLine commandLine, SurlServerOptions options, CustomProtocolServers custom) =>
        options.ProtocolServers.Count == 0 ? commandLine : commandLine with
        {
            ListenUrls = custom.UsesStandIn ? [] : commandLine.ListenUrls,
            Faults =
            [
                .. options.Faults.Select((fault, index) => custom.WithScopeOf(commandLine.Faults[index], fault)),
                .. commandLine.Faults.Skip(options.Faults.Count),
            ],
        };

    /// <summary>The refusal as <c>surl</c> writes it: the message, then the try-help line when it has one.</summary>
    /// <param name="failure">The refusal.</param>
    /// <returns>The exit code and lines.</returns>
    internal static SurlStartFailure ToStartFailure(CommandLineFailure failure) =>
        new(failure.ExitCode, failure.FollowedByTryHelpLine ? [failure.Message, CommandLineFailure.TryHelpLine] : [failure.Message]);

    private static SurlCommandLine RefuseHostOwnedFiles(SurlCommandLine commandLine) =>
        commandLine.LogFile is null && commandLine.TraceFile is null
            ? commandLine
            : throw new ArgumentException(
                "--log-file, --trace and --trace-ascii belong to a host; write the log to SurlServerOptions.Log.", "options");

    private static void AddOAuth2(List<string> arguments, SurlServerOptions options)
    {
        foreach (var client in options.OAuth2Clients)
        {
            arguments.AddRange(["--oauth2-client", client.Id + ":" + client.Secret]);
        }

        AddValue(arguments, options.OAuth2TokenPath, "--oauth2-token-path");
        AddValue(arguments, options.OAuth2TokenLifetime is { } lifetime ? WholeSeconds(lifetime) : null, "--oauth2-token-lifetime");
        AddFlag(arguments, options.OAuth2AllowPlainHttp, "--oauth2-allow-http");
        OAuth2OpenIdArguments.Add(arguments, options);
    }

    private static string WholeSeconds(TimeSpan duration) =>
        (duration.Ticks / TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture);

    // Texts here never hold a secret: they name the property, not the client.
    private static void ThrowIfOAuth2Misused(SurlServerOptions options)
    {
        if (options.OAuth2Clients.Any(client => client?.Id is null || client.Secret is null || client.Id.Contains(':')))
        {
            throw new ArgumentException(
                "OAuth2Clients may not hold null, a null id or secret, or an id with ':'.", nameof(options));
        }

        if (options.OAuth2TokenLifetime is { } lifetime && lifetime.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentException("OAuth2TokenLifetime must be a whole number of seconds.", nameof(options));
        }

        OAuth2OpenIdArguments.ThrowIfMisused(options);
    }

    private static void AddAuthentication(List<string> arguments, SurlServerOptions options)
    {
        foreach (var account in options.Accounts)
        {
            arguments.AddRange(["--user", account.UserName + ":" + account.Password]);
        }

        AddValue(arguments, options.UserFile, "--user-file");
        AddValue(arguments, options.AuthenticationMethods.Count > 0 ? string.Join(",", options.AuthenticationMethods) : null, "--auth");
        AddFlag(arguments, options.AllowAnonymous, "--allow-anonymous");
        AddFlag(arguments, options.AllowPlaintextAuthentication, "--allow-plaintext-auth");
        AddFlag(arguments, options.DpopRequired, "--dpop-required");
        AddItems(arguments, "--dpop-bind", options.DpopBind);
        AddFlag(arguments, options.DpopNonce, "--dpop-nonce");
        AddValue(arguments, options.DpopNonceLifetimeSeconds?.ToString(CultureInfo.InvariantCulture), "--dpop-nonce-lifetime");
        AddValue(arguments, options.DpopIatWindowSeconds?.ToString(CultureInfo.InvariantCulture), "--dpop-iat-window");
        AddItems(arguments, "--dpop-alg", options.DpopAlgorithms);
        AddValue(arguments, options.DpopSeed?.ToString(CultureInfo.InvariantCulture), "--dpop-seed");
    }

    private static void AddTls(List<string> arguments, SurlServerOptions options)
    {
        if (options.LowestTlsVersion is { } lowest)
        {
            arguments.Add("--tlsv" + TlsVersionNumber(lowest, nameof(options.LowestTlsVersion)));
        }

        if (options.HighestTlsVersion is { } highest)
        {
            arguments.AddRange(["--tls-max", TlsVersionNumber(highest, nameof(options.HighestTlsVersion))]);
        }

        AddValue(arguments, options.CertificateFile, "--cert");
        AddValue(arguments, options.CertificateType, "--cert-type");
        AddValue(arguments, options.KeyFile, "--key");
        AddValue(arguments, options.KeyType, "--key-type");
        AddValue(arguments, options.KeyPassphrase, "--pass");
        AddFlag(arguments, options.SelfSigned, "--self-signed");
        AddValue(arguments, options.CaCertificateFile, "--cacert");
        AddItems(arguments, "--ech-key", options.EchKeyFiles);
        AddValue(arguments, options.ThrowawayEchKeyPublicName, "--throwaway-ech-key");
        foreach (var hostKeyFile in options.HostKeyFiles)
        {
            arguments.AddRange(["--hostkey", hostKeyFile]);
        }

        AddFlag(arguments, options.ThrowawayHostKey, "--throwaway-hostkey");
        AddFlag(arguments, options.AllowTcpForwarding, "--allow-tcp-forwarding");
        AddItems(arguments, "--tcp-forwarding-destination", options.TcpForwardingDestinations);
    }

    private static void AddLimits(List<string> arguments, SurlServerOptions options)
    {
        AddValue(arguments, FormatInvariant(options.MaxConnections), "--max-connections");
        AddValue(arguments, FormatInvariant(options.MaxConnectionsPerAddress), "--max-connections-per-address");
        AddValue(arguments, FormatSeconds(options.IdleTimeout), "--idle-timeout");
        AddValue(arguments, FormatSeconds(options.MaxTime), "--max-time");
        AddValue(arguments, FormatSeconds(options.ShutdownGracePeriod), "--shutdown-grace");
        AddValue(arguments, FormatInvariant(options.MaxFileSize), "--max-filesize");
        AddValue(arguments, FormatInvariant(options.MaxRequestHeadBytes), "--max-request-head");
        AddValue(arguments, FormatInvariant(options.RandomSeed), "--random-seed");
    }

    private static string? FormatInvariant<T>(T? value)
        where T : struct, IFormattable =>
        value?.ToString(null, CultureInfo.InvariantCulture);

    // Seconds as <seconds> reads them back, tick for tick; no limit is 0, as on the command line.
    private static string? FormatSeconds(TimeSpan? duration) => duration switch
    {
        null => null,
        { Ticks: <= 0 } => "0",
        { Ticks: var ticks } => (ticks / (decimal)TimeSpan.TicksPerSecond).ToString(CultureInfo.InvariantCulture),
    };

    private static void AddItems(List<string> arguments, string option, IEnumerable<string> items)
    {
        foreach (var item in items)
        {
            arguments.AddRange([option, item]);
        }
    }

    private static void AddValue(List<string> arguments, string? value, string option)
    {
        if (value is not null)
        {
            arguments.AddRange([option, value]);
        }
    }

    private static void AddFlag(List<string> arguments, bool isOn, string option)
    {
        if (isOn)
        {
            arguments.Add(option);
        }
    }
}
