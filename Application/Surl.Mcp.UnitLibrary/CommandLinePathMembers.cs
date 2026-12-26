using System.Collections.Frozen;
using Surl.Cli;

namespace Surl.Mcp;

/// <summary>
/// Which <see cref="SurlCommandLine"/> members hold a local path and which do not (ADR-0103 decision 4). Every
/// member is in exactly one of <see cref="PathMembers"/> and <see cref="MembersWithoutPaths"/>, and a test fails on
/// a member neither names, so a new path option cannot slip past the root check.
/// </summary>
internal static class CommandLinePathMembers
{
    /// <summary>Each member that holds local paths, with the option a refusal names and how its paths are read.</summary>
    public static IReadOnlyList<CommandLinePathMember> PathMembers { get; } =
    [
        new(nameof(SurlCommandLine.ListenUrls), "a Unix domain socket listen URL", commandLine => commandLine.ListenUrls
            .Where(listenUrl => listenUrl.UnixSocket is { IsAbstract: false })
            .Select(listenUrl => listenUrl.UnixSocket!.Name)),
        new(nameof(SurlCommandLine.DataDirectory), "--directory", commandLine => OneOrNone(commandLine.DataDirectory)),
        new(nameof(SurlCommandLine.TraceFile), "--trace", commandLine => OneOrNone(commandLine.TraceFile)),
        new(nameof(SurlCommandLine.LogFile), "--log-file", commandLine => OneOrNone(commandLine.LogFile)),
        new(nameof(SurlCommandLine.CertificateFile), "--cert", commandLine => OneOrNone(commandLine.CertificateFile)),
        new(nameof(SurlCommandLine.KeyFile), "--key", commandLine => OneOrNone(commandLine.KeyFile)),
        new(nameof(SurlCommandLine.CaCertificateFile), "--cacert", commandLine => OneOrNone(commandLine.CaCertificateFile)),
        new(nameof(SurlCommandLine.SrpVerifierFile), "--srp-verifiers", commandLine => OneOrNone(commandLine.SrpVerifierFile)),
        new(nameof(SurlCommandLine.SrpGroupFile), "--srp-groups", commandLine => OneOrNone(commandLine.SrpGroupFile)),
        new(nameof(SurlCommandLine.UserFile), "--user-file", commandLine => OneOrNone(commandLine.UserFile)),
        new(nameof(SurlCommandLine.UserLdap), "--user-ldap", commandLine => commandLine.UserLdap is { } source
            ? new[] { source.BindPasswordFile, source.CaFile }.OfType<string>()
            : []),
        new(nameof(SurlCommandLine.ProxyUserFile), "--proxy-user-file", commandLine => OneOrNone(commandLine.ProxyUserFile)),
        new(nameof(SurlCommandLine.KeytabFile), "--keytab", commandLine => OneOrNone(commandLine.KeytabFile)),
        new(nameof(SurlCommandLine.HostKeyFiles), "--hostkey", commandLine => commandLine.HostKeyFiles),
        new(nameof(SurlCommandLine.HostCertificateFiles), "--hostcert", commandLine => commandLine.HostCertificateFiles),
        new(nameof(SurlCommandLine.AuthorizedKeys), "--authorized-keys", commandLine => commandLine.AuthorizedKeys.Select(keys => keys.File)),
        new(nameof(SurlCommandLine.MailboxFiles), "--mailbox-file", commandLine => commandLine.MailboxFiles),
        new(nameof(SurlCommandLine.Shares), "--share", commandLine => commandLine.Shares.Select(share => share.Path)),
        new(nameof(SurlCommandLine.ControlTokenFile), "--control-token-file", commandLine => OneOrNone(commandLine.ControlTokenFile)),
        new(nameof(SurlCommandLine.ConfigFiles), "--config", commandLine => commandLine.ConfigFiles),
        new(nameof(SurlCommandLine.OAuth2SigningKeyFile), "--oauth2-signing-key", commandLine => OneOrNone(commandLine.OAuth2SigningKeyFile)),
        new(nameof(SurlCommandLine.EventStreams), "--sse", commandLine => commandLine.EventStreams.Select(stream => stream.File)),
        new(nameof(SurlCommandLine.WireGuardPrivateKeyFile), "--wireguard-private-key", commandLine => OneOrNone(commandLine.WireGuardPrivateKeyFile)),
        new(nameof(SurlCommandLine.WireGuardPresharedKeys), "--wireguard-preshared-key", commandLine => commandLine.WireGuardPresharedKeys.Select(key => key.File)),
        new(nameof(SurlCommandLine.OdohKeyFile), "--odoh-key", commandLine => OneOrNone(commandLine.OdohKeyFile)),
        new(nameof(SurlCommandLine.PrivacyPassKeyFile), "--privacy-pass-key", commandLine => OneOrNone(commandLine.PrivacyPassKeyFile)),
        new(nameof(SurlCommandLine.PrivacyPassTokenKeyFile), "--privacy-pass-token-key", commandLine => OneOrNone(commandLine.PrivacyPassTokenKeyFile)),
        new(nameof(SurlCommandLine.PrivacyPassVoprfKeyFile), "--privacy-pass-voprf-key", commandLine => OneOrNone(commandLine.PrivacyPassVoprfKeyFile)),
        new(nameof(SurlCommandLine.OhttpKeyFile), "--ohttp-key", commandLine => OneOrNone(commandLine.OhttpKeyFile)),
    ];

    /// <summary>
    /// Every member that holds no local path, or none the root check does not already read through another member:
    /// <see cref="SurlCommandLine.UnixSocket"/>'s socket file is also set on its listen URL, which
    /// <see cref="SurlCommandLine.ListenUrls"/>' row reads.
    /// </summary>
    public static FrozenSet<string> MembersWithoutPaths { get; } = FrozenSet.ToFrozenSet(
    [
        nameof(SurlCommandLine.UnixSocket),
        nameof(SurlCommandLine.NamedPipe),
        nameof(SurlCommandLine.VmSocket),
        nameof(SurlCommandLine.LogLevel),
        nameof(SurlCommandLine.ShowError),
        nameof(SurlCommandLine.TraceLayout),
        nameof(SurlCommandLine.TraceTime),
        nameof(SurlCommandLine.WriteOut),
        nameof(SurlCommandLine.AllowUploads),
        nameof(SurlCommandLine.ListDirectories),
        nameof(SurlCommandLine.FollowSymlinks),
        nameof(SurlCommandLine.ServeDotFiles),
        nameof(SurlCommandLine.AllowZoneTransfer),
        nameof(SurlCommandLine.Cookies),
        nameof(SurlCommandLine.ResponseHeaders),
        nameof(SurlCommandLine.AcceptClientHints),
        nameof(SurlCommandLine.CriticalClientHints),
        nameof(SurlCommandLine.ClientHintVariants),
        nameof(SurlCommandLine.OAuth2Clients),
        nameof(SurlCommandLine.OAuth2TokenPath),
        nameof(SurlCommandLine.OAuth2TokenLifetimeSeconds),
        nameof(SurlCommandLine.OAuth2AllowHttp),
        nameof(SurlCommandLine.OAuth2PublicClients),
        nameof(SurlCommandLine.OAuth2RedirectUris),
        nameof(SurlCommandLine.OAuth2Users),
        nameof(SurlCommandLine.OAuth2Issuer),
        nameof(SurlCommandLine.OAuth2TokenFormat),
        nameof(SurlCommandLine.OAuth2RefreshLifetimeSeconds),
        nameof(SurlCommandLine.OAuth2AllowPlainPkce),
        nameof(SurlCommandLine.OAuth2Seed),
        nameof(SurlCommandLine.WebDav),
        nameof(SurlCommandLine.WireGuardPeers),
        nameof(SurlCommandLine.WireGuardAddress),
        nameof(SurlCommandLine.WireGuardMtu),
        nameof(SurlCommandLine.WireGuardAcceptAnyPeer),
        nameof(SurlCommandLine.WireGuardSeed),
        nameof(SurlCommandLine.OdohTarget),
        nameof(SurlCommandLine.OdohProxy),
        nameof(SurlCommandLine.OdohSeed),
        nameof(SurlCommandLine.OdohProxyInsecure),
        nameof(SurlCommandLine.DpopRequired),
        nameof(SurlCommandLine.DpopBind),
        nameof(SurlCommandLine.DpopNonce),
        nameof(SurlCommandLine.DpopNonceLifetimeSeconds),
        nameof(SurlCommandLine.DpopIatWindowSeconds),
        nameof(SurlCommandLine.DpopAlgorithms),
        nameof(SurlCommandLine.DpopSeed),
        nameof(SurlCommandLine.MasqueAddress),
        nameof(SurlCommandLine.MasqueClientAddress),
        nameof(SurlCommandLine.CompressionDictionaries),
        nameof(SurlCommandLine.OhttpGatewayPath),
        nameof(SurlCommandLine.OhttpRelays),
        nameof(SurlCommandLine.OhttpSeed),
        nameof(SurlCommandLine.OhttpRelayInsecure),
        nameof(SurlCommandLine.OtlpReceiver),
        nameof(SurlCommandLine.OtlpPathPrefix),
        nameof(SurlCommandLine.ResumableUploads),
        nameof(SurlCommandLine.ResumableUploadLifetimeSeconds),
        nameof(SurlCommandLine.PrivacyPassIssuer),
        nameof(SurlCommandLine.PrivacyPassIssuerPath),
        nameof(SurlCommandLine.PrivacyPassIssuerName),
        nameof(SurlCommandLine.PrivacyPassSeed),
        nameof(SurlCommandLine.PrivacyPassTypes),
        nameof(SurlCommandLine.RequirePrivateTokenPaths),
        nameof(SurlCommandLine.DeliveredTo),
        nameof(SurlCommandLine.DnsTransports),
        nameof(SurlCommandLine.SyslogTransports),
        nameof(SurlCommandLine.KafkaFetchCompression),
        nameof(SurlCommandLine.MqttHoldSubscriptionCount),
        nameof(SurlCommandLine.Mqtt5DisconnectAfterRetained),
        nameof(SurlCommandLine.DnsListenUrlsWithPort),
        nameof(SurlCommandLine.MaxConnections),
        nameof(SurlCommandLine.MaxConnectionsPerAddress),
        nameof(SurlCommandLine.IdleTimeout),
        nameof(SurlCommandLine.MaxTime),
        nameof(SurlCommandLine.Limits),
        nameof(SurlCommandLine.LowestTlsVersion),
        nameof(SurlCommandLine.HighestTlsVersion),
        nameof(SurlCommandLine.CertificateType),
        nameof(SurlCommandLine.KeyType),
        nameof(SurlCommandLine.KeyPassphrase),
        nameof(SurlCommandLine.TlsAuthenticationType),
        nameof(SurlCommandLine.TlsUser),
        nameof(SurlCommandLine.TlsPassword),
        nameof(SurlCommandLine.ServesTlsSrp),
        nameof(SurlCommandLine.Accounts),
        nameof(SurlCommandLine.ProxyListenUrls),
        nameof(SurlCommandLine.ProxyAccounts),
        nameof(SurlCommandLine.ProxyAllowedOrigins),
        nameof(SurlCommandLine.Groups),
        nameof(SurlCommandLine.MailDomains),
        nameof(SurlCommandLine.Mailboxes),
        nameof(SurlCommandLine.MailAliases),
        nameof(SurlCommandLine.MailCatchAlls),
        nameof(SurlCommandLine.SharedFolders),
        nameof(SurlCommandLine.ShareAccess),
        nameof(SurlCommandLine.Buckets),
        nameof(SurlCommandLine.Topics),
        nameof(SurlCommandLine.Queues),
        nameof(SurlCommandLine.TopicMaps),
        nameof(SurlCommandLine.TopicAccess),
        nameof(SurlCommandLine.Faults),
        nameof(SurlCommandLine.Seeds),
        nameof(SurlCommandLine.ControlListenUrl),
        nameof(SurlCommandLine.RandomSeed),
        nameof(SurlCommandLine.AllowAnonymous),
        nameof(SurlCommandLine.AllowPlaintextAuthentication),
        nameof(SurlCommandLine.GivenAuthenticationMethods),
        nameof(SurlCommandLine.AcceptedAuthenticationMethods),
        nameof(SurlCommandLine.GivenProxyAuthenticationMethods),
        nameof(SurlCommandLine.AcceptedProxyAuthenticationMethods),
        nameof(SurlCommandLine.SelfSigned),
        nameof(SurlCommandLine.S3Plaintext),
        nameof(SurlCommandLine.OciPlaintext),
        nameof(SurlCommandLine.AzPlaintext),
        nameof(SurlCommandLine.GsPlaintext),
        nameof(SurlCommandLine.ThrowawayHostKey),
        nameof(SurlCommandLine.AllowWeakSshAlgorithms),
        nameof(SurlCommandLine.AllowTcpForwarding),
        nameof(SurlCommandLine.TcpForwardingDestinations),
        nameof(SurlCommandLine.SshCiphers),
        nameof(SurlCommandLine.SshMacs),
        nameof(SurlCommandLine.WsEcho),
        nameof(SurlCommandLine.WsSubprotocols),
        nameof(SurlCommandLine.WsSubprotocolRequired),
        nameof(SurlCommandLine.WsExtendedConnect),
        nameof(SurlCommandLine.Http3),
    ], StringComparer.Ordinal);

    /// <summary>Every local path <paramref name="commandLine"/> names, each with the option that names it, in table order.</summary>
    /// <param name="commandLine">The parsed command line.</param>
    /// <returns>Each option and path.</returns>
    public static IEnumerable<(string OptionName, string Path)> PathsOf(SurlCommandLine commandLine) =>
        PathMembers.SelectMany(member => member.ReadPaths(commandLine).Select(path => (member.OptionName, path)));

    private static IEnumerable<string> OneOrNone(string? path) => path is null ? [] : [path];
}
