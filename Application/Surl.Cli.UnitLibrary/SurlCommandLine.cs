using System.Security.Authentication;
using Surl.Cookies;
using Surl.Core;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// A command line that asks <c>surl</c> to serve: the listen URLs and every Phase 1 option
/// value, with ADR-0007 section 2's default for each option not given (ADR-0031's for
/// <c>--directory</c>). A new instance holds only the defaults and no listen URL.
/// </summary>
/// <remarks>
/// Seconds are <see cref="TimeSpan"/>s and 0 seconds is <see cref="Timeout.InfiniteTimeSpan"/>,
/// except <see cref="ShutdownGracePeriod"/>, where 0 is <see cref="TimeSpan.Zero"/>;
/// a byte or connection count of 0 is no limit (ADR-0006 section 1).
/// </remarks>
public sealed record SurlCommandLine
{
    /// <summary>The listen URLs, in command-line order.</summary>
    public IReadOnlyList<ListenUrl> ListenUrls { get; init; } = [];

    /// <summary>
    /// Every <c>-K</c>/<c>--config</c> file read, as given, in the order each was opened, the ones a
    /// config file names included and <c>-</c> for standard input, so a file other users can read is
    /// warned at start (ADR-0101, decision 5). None by default.
    /// </summary>
    public IReadOnlyList<string> ConfigFiles { get; init; } = [];

    /// <summary>
    /// The Unix domain socket the one listen URL listens on instead of a TCP port, set by the last
    /// of <c>--unix-socket &lt;path&gt;</c> and <c>--abstract-unix-socket &lt;name&gt;</c>
    /// (ADR-0094, decision 1); <see langword="null"/> by default, when every listen URL listens
    /// on TCP. Once the whole line is read, the parser also sets it on that listen URL's
    /// <see cref="ListenUrl.UnixSocket"/>.
    /// </summary>
    public UnixSocketAddress? UnixSocket { get; init; }

    /// <summary>
    /// The Windows named pipe the one listen URL listens on instead of a TCP port, set by the last
    /// <c>--named-pipe &lt;name&gt;</c> (ADR-0217, decision 1); <see langword="null"/> by default. Once the whole
    /// line is read, the parser also sets it on that listen URL's <see cref="ListenUrl.NamedPipe"/>.
    /// </summary>
    public NamedPipeAddress? NamedPipe { get; init; }

    /// <summary>
    /// The Hyper-V socket or vsock the one listen URL listens on instead of a TCP port, set by the last
    /// <c>--vm-socket &lt;endpoint&gt;</c> (ADR-0218, decision 1); <see langword="null"/> by default. Once the whole
    /// line is read, the parser also sets it on that listen URL's <see cref="ListenUrl.VmSocket"/>.
    /// </summary>
    public VmSocketAddress? VmSocket { get; init; }

    /// <summary>
    /// The data directory as given with <c>--directory</c>; <see langword="null"/> by default,
    /// when surl serves an in-memory file system instead (ADR-0031 decisions 1 and 4).
    /// </summary>
    public string? DataDirectory { get; init; }

    /// <summary>
    /// The log level (ADR-0033 section 2): set by the last of <c>-s</c>, <c>--no-silent</c>,
    /// <c>-v</c>, <c>--no-verbose</c>, <c>--log-level</c>, <c>--trace</c> and
    /// <c>--trace-ascii</c>, then raised from <see cref="LogLevel.None"/> to
    /// <see cref="LogLevel.Error"/> by <see cref="ShowError"/> once the whole line is read.
    /// <see cref="LogLevel.Info"/> by default.
    /// </summary>
    public LogLevel LogLevel { get; init; } = LogLevel.Info;

    /// <summary>
    /// <c>-S</c>/<c>--show-error</c>: whether it was given (and not reversed). The parser has
    /// already applied it to <see cref="LogLevel"/>. Off by default.
    /// </summary>
    public bool ShowError { get; init; }

    /// <summary>
    /// The file of the last <c>--trace</c> or <c>--trace-ascii</c>, as given (<c>-</c> is
    /// stdout), when <see cref="LogLevel"/> is <see cref="LogLevel.Trace"/>; otherwise, and
    /// by default, none.
    /// </summary>
    public string? TraceFile { get; init; }

    /// <summary>
    /// The layout of the last <c>--trace</c> (<see cref="TraceDumpLayout.HexAndAscii"/>) or
    /// <c>--trace-ascii</c> (<see cref="TraceDumpLayout.Ascii"/>);
    /// <see cref="TraceDumpLayout.HexAndAscii"/> by default, as <c>--log-level trace</c>
    /// alone dumps.
    /// </summary>
    public TraceDumpLayout TraceLayout { get; init; } = TraceDumpLayout.HexAndAscii;

    /// <summary><c>--trace-time</c>: stamp each exchange log line with the local time. Off by default.</summary>
    public bool TraceTime { get; init; }

    /// <summary>
    /// <c>-w</c> / <c>--write-out</c>: the format printed to stdout once per exchange, as
    /// <see cref="WriteOutFormat.Expand"/> reads it (BL-1663); <see langword="null"/> prints nothing.
    /// </summary>
    public string? WriteOut { get; init; }

    /// <summary>
    /// <c>--log-file</c>: the file the log stream is appended to, as given (<c>-</c> is
    /// stdout); none by default, when the log stream is stderr.
    /// </summary>
    public string? LogFile { get; init; }

    /// <summary><c>--allow-uploads</c>: accept uploads into the served files. Off by default.</summary>
    public bool AllowUploads { get; init; }

    /// <summary><c>--list-directories</c>: answer directory listings. Off by default.</summary>
    public bool ListDirectories { get; init; }

    /// <summary>
    /// <c>--follow-symlinks</c>: follow a link whose final target stays inside the served
    /// directory. Off by default.
    /// </summary>
    public bool FollowSymlinks { get; init; }

    /// <summary>
    /// <c>--allow-peer-links</c>: let a peer make links in the content store (ADR-0242 decision 1). Off by
    /// default. It neither needs nor implies <see cref="AllowUploads"/> or <see cref="FollowSymlinks"/>.
    /// </summary>
    public bool AllowPeerLinks { get; init; }

    /// <summary>
    /// <c>--haproxy-protocol</c>: read a PROXY protocol header first on each connection and believe the client
    /// address it claims (ADR-0239 decision 1). Off by default; warns at start.
    /// </summary>
    public bool HaproxyProtocol { get; init; }

    /// <summary><c>--serve-dot-files</c>: serve paths with a segment starting with <c>.</c>. Off by default.</summary>
    public bool ServeDotFiles { get; init; }

    /// <summary>
    /// <c>--allow-zone-transfer</c>: answer AXFR and IXFR from the DNS server's zones
    /// (ADR-0092 decision 4). Off by default, when every zone transfer is refused.
    /// </summary>
    public bool AllowZoneTransfer { get; init; }

    /// <summary>
    /// <c>--mail-delivered-to</c>: the mail store keeps each owner's own copy of a message, beginning with one
    /// <c>Delivered-To</c> line per envelope address that reached it (ADR-0053 amendment 1 decision 1). Off by
    /// default, when stored mail has the bytes it always had.
    /// </summary>
    public bool DeliveredTo { get; init; }

    /// <summary>
    /// <c>--max-connections</c>: concurrent connections and datagram flows, all listeners
    /// together; 0 is no limit. 1024 by default.
    /// </summary>
    public int MaxConnections { get; init; } = 1024;

    /// <summary>
    /// <c>--max-connections-per-address</c>: concurrent connections and flows from one remote
    /// IP address; 0 is no limit. 100 by default.
    /// </summary>
    public int MaxConnectionsPerAddress { get; init; } = 100;

    /// <summary><c>--idle-timeout</c>: close an exchange after this long with no byte moving. 120 seconds by default.</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary><c>-m</c>/<c>--max-time</c>: the longest one exchange may last. 3600 seconds by default.</summary>
    public TimeSpan MaxTime { get; init; } = TimeSpan.FromSeconds(3600);

    /// <summary>
    /// <c>--shutdown-grace</c>: how long a stop waits for open exchanges before cancelling them, and then
    /// again before ending the lingering closes (ADR-0237); <see cref="TimeSpan.Zero"/> cancels at once.
    /// <see cref="ServingEngine.DefaultShutdownGracePeriod"/>, 5 seconds, by default.
    /// </summary>
    public TimeSpan ShutdownGracePeriod { get; init; } = ServingEngine.DefaultShutdownGracePeriod;

    /// <summary>
    /// The per-exchange limits (ADR-0007 section 3): <c>--head-timeout</c> sets
    /// <see cref="ExchangeLimits.HeadTimeout"/> (a connection's first head is timed by one clock that starts when
    /// surl begins to serve it and covers an implicit-TLS handshake; each later head gets the whole timeout;
    /// ADR-0006 Amendment 6), <c>--max-request-head</c>
    /// <see cref="ExchangeLimits.MaxRequestHeadBytes"/>, <c>--max-line</c>
    /// <see cref="ExchangeLimits.MaxLineBytes"/>, <c>--max-message</c>
    /// <see cref="ExchangeLimits.MaxMessageBytes"/> and <c>--max-filesize</c>
    /// <see cref="ExchangeLimits.MaxUploadBytes"/>. <see cref="ExchangeLimits.Default"/> by default.
    /// </summary>
    public ExchangeLimits Limits { get; init; } = ExchangeLimits.Default;

    /// <summary>
    /// The lowest TLS version accepted, set by the last of <c>--tlsv1.0</c> to <c>--tlsv1.3</c>;
    /// <see cref="SslProtocols.Tls12"/> by default.
    /// </summary>
    public SslProtocols LowestTlsVersion { get; init; } = SslProtocols.Tls12;

    /// <summary><c>--tls-max</c>: the highest TLS version accepted; <see cref="SslProtocols.Tls13"/> by default.</summary>
    public SslProtocols HighestTlsVersion { get; init; } = SslProtocols.Tls13;

    /// <summary><c>--cert</c>: the server certificate file for secure schemes, as given; none by default.</summary>
    public string? CertificateFile { get; init; }

    /// <summary><c>--cert-type</c>: the format of <see cref="CertificateFile"/>; <see cref="CertificateFileFormat.Pem"/> by default.</summary>
    public CertificateFileFormat CertificateType { get; init; } = CertificateFileFormat.Pem;

    /// <summary><c>--key</c>: the private key file for <see cref="CertificateFile"/>, as given; none by default.</summary>
    public string? KeyFile { get; init; }

    /// <summary><c>--key-type</c>: the format of <see cref="KeyFile"/>; <see cref="CertificateFileFormat.Pem"/> by default.</summary>
    public CertificateFileFormat KeyType { get; init; } = CertificateFileFormat.Pem;

    /// <summary>
    /// <c>--pass</c>: the passphrase for an encrypted <see cref="KeyFile"/>, a PKCS#12
    /// <see cref="CertificateFile"/> or an encrypted <see cref="HostKeyFiles"/> key (ADR-0051
    /// decision 4), as given, the empty string included; none by default.
    /// </summary>
    public string? KeyPassphrase { get; init; }

    /// <summary>
    /// The Encrypted Client Hello key files from every <c>--ech-key</c>, as given, in command-line order
    /// (ADR-0240 decision 1). None by default.
    /// </summary>
    public IReadOnlyList<string> EchKeyFiles { get; init; } = [];

    /// <summary>
    /// <c>--throwaway-ech-key</c>: the public name of the Encrypted Client Hello key to make at start
    /// (ADR-0240 decisions 1 and 3); a repeat replaces the earlier name. None by default.
    /// </summary>
    public string? ThrowawayEchKeyPublicName { get; init; }

    /// <summary>
    /// <c>--cacert</c>: the file of trust anchors that verify a client certificate, as given;
    /// none by default.
    /// </summary>
    public string? CaCertificateFile { get; init; }

    /// <summary><c>--tlsauthtype</c>: how every TLS listener authenticates; none (certificates) by default (ADR-0122 decision 6).</summary>
    public TlsAuthenticationType? TlsAuthenticationType { get; init; }

    /// <summary><c>--tlsuser</c>: the one TLS-SRP account's user name, as given; none by default (ADR-0122 decision 4).</summary>
    public string? TlsUser { get; init; }

    /// <summary><c>--tlspassword</c>: the one TLS-SRP account's password, as given; none by default (ADR-0122 decision 4).</summary>
    public string? TlsPassword { get; init; }

    /// <summary><c>--srp-verifiers</c>: a GnuTLS <c>tpasswd</c> file of TLS-SRP accounts, as given; none by default (ADR-0122 decision 4).</summary>
    public string? SrpVerifierFile { get; init; }

    /// <summary><c>--srp-groups</c>: the GnuTLS <c>tpasswd.conf</c> file <see cref="SrpVerifierFile"/>'s index column names, as given; none by default.</summary>
    public string? SrpGroupFile { get; init; }

    /// <summary>
    /// Whether every TLS listener serves TLS-SRP instead of a certificate: any of <c>--tlsauthtype</c>,
    /// <c>--tlsuser</c>, <c>--tlspassword</c>, <c>--srp-verifiers</c> and <c>--srp-groups</c> is given
    /// (ADR-0122 decision 6; <c>--tlsuser</c> with <c>--tlspassword</c> implies <c>--tlsauthtype SRP</c>, as in curl).
    /// </summary>
    public bool ServesTlsSrp =>
        TlsAuthenticationType is not null || TlsUser is not null || TlsPassword is not null || SrpVerifierFile is not null || SrpGroupFile is not null;

    /// <summary>
    /// The accounts from every <c>-u</c>/<c>--user</c>, in command-line order: each one adds an
    /// account, and no user name is given twice (ADR-0032 section 1). None by default.
    /// </summary>
    public IReadOnlyList<CommandLineAccount> Accounts { get; init; } = [];

    /// <summary>
    /// <c>--user-ldap</c>: the LDAP directory password logins are checked against beside the accounts
    /// (ADR-0149); none by default. At most one is given.
    /// </summary>
    public ConfiguredLdapAccountSource? UserLdap { get; init; }

    /// <summary>
    /// <c>--user-file</c>: the file of more accounts, as given; none by default. It is read
    /// when surl starts serving, not while parsing (ADR-0032 section 2).
    /// </summary>
    public string? UserFile { get; init; }

    /// <summary>
    /// The proxy listen URLs from every <c>-x</c>/<c>--proxy</c>, in command-line order, each read by
    /// <see cref="ListenUrlParser.ParseProxy"/> and so <c>http</c>, <c>https</c>, <c>socks4</c>,
    /// <c>socks4a</c>, <c>socks5</c> or <c>socks5h</c> (<see cref="ProxyDefaultPorts"/>), with
    /// <see cref="ListenUrl.IsProxy"/> set (ADR-0088 decision 7, ADR-0121 decision 5). None by default.
    /// </summary>
    public IReadOnlyList<ListenUrl> ProxyListenUrls { get; init; } = [];

    /// <summary>
    /// The proxy's accounts from every <c>-U</c>/<c>--proxy-user</c>, in command-line order, read as <c>-u</c>
    /// reads (ADR-0088 decision 5). They are the proxy's alone, separate from <see cref="Accounts"/>. None by
    /// default, when the proxy takes no login.
    /// </summary>
    public IReadOnlyList<CommandLineAccount> ProxyAccounts { get; init; } = [];

    /// <summary>
    /// <c>--proxy-user-file</c>: the file of more proxy accounts in ADR-0032 section 2's format, as given; none by
    /// default. It is read when surl starts serving, not while parsing (ADR-0088 decision 5).
    /// </summary>
    public string? ProxyUserFile { get; init; }

    /// <summary>
    /// The <c>--proxy-auth</c> words of the last <c>--proxy-auth</c>, lower-case and in ADR-0032 section 3's order,
    /// the methods the proxy accepts and offers (ADR-0088 decision 5); <see langword="null"/> when
    /// <c>--proxy-auth</c> was not given. They are the proxy's alone, separate from
    /// <see cref="GivenAuthenticationMethods"/>.
    /// </summary>
    public IReadOnlyList<string>? GivenProxyAuthenticationMethods { get; init; }

    /// <summary>
    /// The methods the proxy accepts: <see cref="GivenProxyAuthenticationMethods"/>, or ADR-0088 decision 5's
    /// default set (<c>digest</c> and <c>basic</c>) when <c>--proxy-auth</c> was not given, in ADR-0032 section 3's
    /// order.
    /// </summary>
    public IReadOnlyList<string> AcceptedProxyAuthenticationMethods => GivenProxyAuthenticationMethods ?? DefaultProxyAuthenticationMethods;

    /// <summary>
    /// The ranges from every <c>--proxy-allow-origin</c>, in command-line order, that widen the proxy's
    /// loopback-only origin rule (ADR-0088 decisions 2 and 7). None by default.
    /// </summary>
    public IReadOnlyList<ProxyAllowedOrigin> ProxyAllowedOrigins { get; init; } = [];

    /// <summary>
    /// The groups from every <c>--group</c>, in command-line order; no group name is given twice
    /// (ADR-0101 decisions 4 and 5). None by default. <c>Surl.Composition</c> expands them to
    /// account names at start (ADR-0102 decision 4.1).
    /// </summary>
    public IReadOnlyList<ConfiguredGroup> Groups { get; init; } = [];

    /// <summary>
    /// The mail domains the mail store serves, each as written, in configuration order (ADR-0101
    /// decision 4); <see cref="MailDomainNames.ReadDomain"/> gives the form they are compared in
    /// (ADR-0102 decision 1.1). None by default; each <c>--mail-domain</c> adds one.
    /// </summary>
    public IReadOnlyList<string> MailDomains { get; init; } = [];

    /// <summary>
    /// The mailboxes, each an account and a mail owner named by its normalised address
    /// (<see cref="ConfiguredMailboxReader"/>, ADR-0102 decision 1.2), in configuration order. None
    /// by default; each <c>--mailbox</c> adds one.
    /// </summary>
    public IReadOnlyList<ConfiguredMailbox> Mailboxes { get; init; } = [];

    /// <summary>
    /// The mailbox CSV files, each path as given, in configuration order. They are read when surl
    /// starts serving, by <see cref="MailboxFileReader"/>, not while parsing (ADR-0101 decision 4).
    /// None by default; each <c>--mailbox-file</c> adds one.
    /// </summary>
    public IReadOnlyList<string> MailboxFiles { get; init; } = [];

    /// <summary>
    /// The mail aliases (<see cref="ConfiguredMailAliasReader"/>, ADR-0102 decision 1.3), in configuration order;
    /// no alias address is given twice, outside every mail domain or also a mailbox (ADR-0101 decision 5,
    /// <see cref="ConfiguredMailConflicts"/>). None by default. <c>Surl.Composition</c> hands them to the mail
    /// store, which checks their targets at start (BL-994).
    /// </summary>
    public IReadOnlyList<ConfiguredMailAlias> MailAliases { get; init; } = [];

    /// <summary>
    /// The mail catch-alls (<see cref="ConfiguredMailCatchAllReader"/>, ADR-0102 decision 1.3), in configuration
    /// order; no domain is given twice or is outside the mail domains (ADR-0101 decision 5,
    /// <see cref="ConfiguredMailConflicts"/>). None by default, so mail to an unknown address is discarded.
    /// </summary>
    public IReadOnlyList<ConfiguredMailCatchAll> MailCatchAlls { get; init; } = [];

    /// <summary>
    /// The shared IMAP folders (<see cref="ConfiguredSharedFolderReader"/>, ADR-0102 decision 1.6), in
    /// configuration order; no name is given twice (ADR-0101 decision 5, <see cref="ConfiguredMailConflicts"/>).
    /// None by default. <c>Surl.Composition</c> expands their members at start (BL-994).
    /// </summary>
    public IReadOnlyList<ConfiguredSharedFolder> SharedFolders { get; init; } = [];

    /// <summary>
    /// The shares, each a top-level content folder on disk (<see cref="ConfiguredShareReader"/>, ADR-0102
    /// decision 2.1), in configuration order; no share name is given twice (ADR-0101 decision 5). None by
    /// default. <c>Surl.Composition</c> opens each path and expands each scheme to its TLS twin at start (BL-988).
    /// </summary>
    public IReadOnlyList<ConfiguredShare> Shares { get; init; } = [];

    /// <summary>
    /// Who may read or write in each share (<see cref="ConfiguredShareAccessReader"/>, ADR-0102 decision 2.2), in
    /// configuration order; each names a <see cref="Shares"/> entry, and no share twice (ADR-0101 decision 5).
    /// None by default, so every share is open as the root is.
    /// </summary>
    public IReadOnlyList<ConfiguredShareAccess> ShareAccess { get; init; } = [];

    /// <summary>
    /// The buckets the object-storage servers map onto content paths (<see cref="ConfiguredBucketReader"/>,
    /// ADR-0102 decision 2.4), in configuration order; no bucket name is given twice or is also a share's
    /// (ADR-0101 decision 5). None by default.
    /// </summary>
    public IReadOnlyList<ConfiguredBucket> Buckets { get; init; } = [];

    /// <summary>
    /// The topic filters declared to the message bus (<see cref="ConfiguredTopicReader"/>, ADR-0102 decision
    /// 3.1), in configuration order; no filter is given twice (ADR-0101 decision 5). None by default.
    /// </summary>
    public IReadOnlyList<ConfiguredTopic> Topics { get; init; } = [];

    /// <summary>
    /// The named queues the message bus creates at start (<see cref="ConfiguredQueueReader"/>, ADR-0102
    /// decision 3.2), in configuration order; no name is given twice (ADR-0101 decision 5). None by default.
    /// </summary>
    public IReadOnlyList<ConfiguredQueue> Queues { get; init; } = [];

    /// <summary>
    /// The topic maps between protocols (<see cref="ConfiguredTopicMapReader"/>, ADR-0102 decision 3.3), in
    /// configuration order; no source is given twice (ADR-0101 decision 5). None by default, so ADR-0100
    /// decision 3.2's default mapping applies.
    /// </summary>
    public IReadOnlyList<ConfiguredTopicMap> TopicMaps { get; init; } = [];

    /// <summary>
    /// Who may publish or subscribe on each filter (<see cref="ConfiguredTopicAccessReader"/>, ADR-0102 decision
    /// 3.4), in configuration order; no filter is given twice (ADR-0101 decision 5). None by default, so every
    /// caller may publish and subscribe.
    /// </summary>
    public IReadOnlyList<ConfiguredTopicAccess> TopicAccess { get; init; } = [];

    /// <summary>
    /// The fault rules from every <c>--fault</c>, in command-line order, at most 256 (ADR-0124
    /// decision 4). None by default. <c>Surl.Composition</c> adds them to the fault plan at start.
    /// </summary>
    public IReadOnlyList<ConfiguredFault> Faults { get; init; } = [];

    /// <summary>
    /// The store seeds from every <c>--seed</c>, in command-line order (ADR-0200 decision 5). None by default.
    /// Applying them is done at start, after the stores load and before any listener binds.
    /// </summary>
    public IReadOnlyList<ConfiguredSeed> Seeds { get; init; } = [];

    /// <summary>
    /// The cookies from every <c>--set-cookie</c>, in command-line order, at most 64 (ADR-0189 decision 1). None by
    /// default. <c>Surl.Composition</c> hands them to the HTTP server.
    /// </summary>
    public IReadOnlyList<CookieDefinition> Cookies { get; init; } = [];

    /// <summary>
    /// The fields from every <c>--add-header</c>, in command-line order, at most 64 (ADR-0209 decision 3). None by
    /// default. <c>Surl.Composition</c> hands them to the HTTP and HTTP/3 servers.
    /// </summary>
    public IReadOnlyList<ConfiguredResponseHeader> ResponseHeaders { get; init; } = [];

    /// <summary>
    /// The items from every <c>--accept-ch</c>, in command-line order, at most 64 (ADR-0226 decision 1). None by default.
    /// <c>Surl.Composition</c> hands them to the HTTP and HTTP/3 servers.
    /// </summary>
    public IReadOnlyList<ConfiguredClientHintHeader> AcceptClientHints { get; init; } = [];

    /// <summary>
    /// The items from every <c>--critical-ch</c>, in command-line order, at most 64, each hint also in an <see cref="AcceptClientHints"/>
    /// item with the same pattern (ADR-0226 decisions 1 and 4). None by default.
    /// </summary>
    public IReadOnlyList<ConfiguredClientHintHeader> CriticalClientHints { get; init; } = [];

    /// <summary>
    /// The rules from every <c>--vary</c>, in command-line order, at most 64 (ADR-0226 decisions 1 and 6). None by default.
    /// </summary>
    public IReadOnlyList<ConfiguredClientHintVariant> ClientHintVariants { get; init; } = [];

    /// <summary>
    /// The streams from every <c>--sse</c>, in command-line order, at most 64 (ADR-0220 decision 11). None by default.
    /// <c>Surl.Composition</c> reads each file at start and hands the streams to the HTTP and HTTP/3 servers.
    /// </summary>
    public IReadOnlyList<ConfiguredEventStream> EventStreams { get; init; } = [];

    /// <summary>Every <c>--compression-dictionary</c>, in command-line order, at most 16 (ADR-0214 decision 2). None by default.</summary>
    public IReadOnlyList<ConfiguredCompressionDictionary> CompressionDictionaries { get; init; } = [];

    /// <summary>
    /// The clients from every <c>--oauth2-client</c>, in command-line order, at most 64 (ADR-0211 decision 3). Giving one
    /// turns the OAuth 2.0 provider on; none by default, and then there is no provider.
    /// </summary>
    public IReadOnlyList<OAuth2ClientCredential> OAuth2Clients { get; init; } = [];

    /// <summary><c>--oauth2-token-path</c>: the token endpoint's path; <c>/oauth2/token</c> by default.</summary>
    public string OAuth2TokenPath { get; init; } = OAuth2OptionReader.DefaultTokenPath;

    /// <summary><c>--oauth2-token-lifetime</c>: the lifetime of each token in seconds, 1 to 31536000; 3600 by default.</summary>
    public int OAuth2TokenLifetimeSeconds { get; init; } = OAuth2OptionReader.DefaultTokenLifetimeSeconds;

    /// <summary>
    /// <c>--oauth2-allow-http</c>: lets the provider run on a plain <c>http</c> listen URL, where every secret and token
    /// can be read off the network (ADR-0211 decision 3). A loosening, off by default.
    /// </summary>
    public bool OAuth2AllowHttp { get; init; }

    /// <summary>
    /// The ids from every <c>--oauth2-public-client</c>, in command-line order (ADR-0211 decision 4): clients with no secret,
    /// for the code grant with PKCE and the device grant. They count toward the 64 clients; none by default.
    /// </summary>
    public IReadOnlyList<string> OAuth2PublicClients { get; init; } = [];

    /// <summary>The redirect URIs from every <c>--oauth2-redirect-uri</c>, at most 16 per client; none by default.</summary>
    public IReadOnlyList<OAuth2RedirectUri> OAuth2RedirectUris { get; init; } = [];

    /// <summary>The users from every <c>--oauth2-user</c>, at most 64; none by default, and then no login succeeds.</summary>
    public IReadOnlyList<OAuth2UserDefinition> OAuth2Users { get; init; } = [];

    /// <summary>
    /// <c>--oauth2-signing-key</c>: the PEM file of the key tokens are signed with; <see langword="null"/> when a key is made
    /// at start. A path, read at start by <c>Surl.Composition</c> through the start-file seam.
    /// </summary>
    public string? OAuth2SigningKeyFile { get; init; }

    /// <summary><c>--oauth2-issuer</c>: the issuer URL; <see langword="null"/> means the origin of the listener a request arrived on.</summary>
    public string? OAuth2Issuer { get; init; }

    /// <summary><c>--oauth2-token-format</c>: what access tokens are; <see cref="OAuth2TokenFormat.Opaque"/> by default.</summary>
    public OAuth2TokenFormat OAuth2TokenFormat { get; init; } = OAuth2TokenFormat.Opaque;

    /// <summary>
    /// <c>--oauth2-refresh-lifetime</c>: seconds a refresh token lives, 1 to 31536000; <see langword="null"/> when not given,
    /// and then 86400.
    /// </summary>
    public int? OAuth2RefreshLifetimeSeconds { get; init; }

    /// <summary>
    /// <c>--oauth2-allow-plain-pkce</c>: accepts <c>code_challenge_method=plain</c> (RFC 7636 section 4.2). A loosening, off by default.
    /// </summary>
    public bool OAuth2AllowPlainPkce { get; init; }

    /// <summary>
    /// <c>--oauth2-seed</c>: makes every token, code and the made signing key repeatable (ADR-0211 decision 8); <see langword="null"/>
    /// means they are random. A loosening: the tokens become guessable.
    /// </summary>
    public long? OAuth2Seed { get; init; }

    /// <summary>
    /// <c>--wireguard-private-key</c>: the file holding the WireGuard peer's private key as base64, as given; none by default,
    /// and then a key is made at start (ADR-0219 decision 3). Read at start, never while parsing, and never echoed.
    /// </summary>
    public string? WireGuardPrivateKeyFile { get; init; }

    /// <summary>
    /// The clients from every <c>--wireguard-peer</c>, in command-line order, at most 64 (ADR-0219 decision 3). None by default.
    /// </summary>
    public IReadOnlyList<ConfiguredWireGuardPeer> WireGuardPeers { get; init; } = [];

    /// <summary>
    /// The preshared key files from every <c>--wireguard-preshared-key</c>, in command-line order, one per listed client.
    /// </summary>
    public IReadOnlyList<ConfiguredWireGuardPresharedKey> WireGuardPresharedKeys { get; init; } = [];

    /// <summary>
    /// <c>--wireguard-address</c>: the WireGuard peer's own tunnel address; <see langword="null"/> means 10.77.0.1.
    /// </summary>
    public System.Net.IPAddress? WireGuardAddress { get; init; }

    /// <summary>
    /// <c>--wireguard-mtu</c>: the tunnel MTU, 576 to 1500; <see langword="null"/> means 1420.
    /// </summary>
    public int? WireGuardMtu { get; init; }

    /// <summary>
    /// <c>--wireguard-accept-any-peer</c>: any client key is accepted and its inner addresses are unchecked (ADR-0219
    /// decision 3). A loosening; off by default.
    /// </summary>
    public bool WireGuardAcceptAnyPeer { get; init; }

    /// <summary>
    /// <c>--wireguard-seed</c>: makes the peer's generated key, ephemeral keys, indexes and cookie secrets repeatable (ADR-0219
    /// decision 8); <see langword="null"/> means they are random. A loosening: a seeded key can be guessed.
    /// </summary>
    public long? WireGuardSeed { get; init; }

    /// <summary>
    /// <c>--masque-address</c>: the MASQUE proxy's own address in a CONNECT-IP tunnel (ADR-0216 decision 7), an IPv4 address;
    /// <see langword="null"/> means 10.78.0.1.
    /// </summary>
    public System.Net.IPAddress? MasqueAddress { get; init; }

    /// <summary>
    /// <c>--masque-client-address</c>: the address <c>ADDRESS_ASSIGN</c> gives a CONNECT-IP client (ADR-0216 decision 7), an IPv4
    /// address; <see langword="null"/> means 10.78.0.2.
    /// </summary>
    public System.Net.IPAddress? MasqueClientAddress { get; init; }

    /// <summary>
    /// <c>--odoh-target</c>: the DNS over HTTPS listener also serves <c>/.well-known/odohconfigs</c> and answers Oblivious DoH queries as a
    /// target (ADR-0222 decision 3). Off by default.
    /// </summary>
    public bool OdohTarget { get; init; }

    /// <summary>
    /// <c>--odoh-proxy</c>: the DNS over HTTPS listener also forwards sealed queries at <c>/odoh-proxy</c> to a target over <c>https</c>
    /// (ADR-0222 decision 4). Off by default.
    /// </summary>
    public bool OdohProxy { get; init; }

    /// <summary>
    /// <c>--odoh-key</c>: the file holding the target's X25519 private key as 64 hexadecimal digits, as given; none by default, and then the
    /// key is made from <see cref="OdohSeed"/> or from the operating system's random source (ADR-0222 decision 2). Read at start, never
    /// while parsing, and never echoed.
    /// </summary>
    public string? OdohKeyFile { get; init; }

    /// <summary>
    /// <c>--odoh-seed</c>: makes the target's key (unless <see cref="OdohKeyFile"/> gives it) and every response nonce repeatable (ADR-0222
    /// decision 7); <see langword="null"/> means they are random. A loosening: a seeded key can be guessed.
    /// </summary>
    public long? OdohSeed { get; init; }

    /// <summary>
    /// <c>--odoh-proxy-insecure</c>: the Oblivious DoH proxy accepts any target certificate (ADR-0222 decision 4). A loosening; off by default.
    /// </summary>
    public bool OdohProxyInsecure { get; init; }

    /// <summary>
    /// <c>--dpop-required</c>: the HTTP servers take every token (a configured <c>--user :&lt;token&gt;</c> or the provider's) only as
    /// <c>Authorization: DPoP &lt;token&gt;</c> with one valid proof (ADR-0223 decision 2). It only tightens; off by default.
    /// </summary>
    public bool DpopRequired { get; init; }

    /// <summary><c>--dpop-bind</c>: the RFC 7638 thumbprints a configured token's proof key must be one of, each once, in the order given (ADR-0223 decision 2); empty means any key.</summary>
    public IReadOnlyList<string> DpopBind { get; init; } = [];

    /// <summary><c>--dpop-nonce</c>: the resource server demands a server nonce in every proof (ADR-0223 decision 6). Off by default.</summary>
    public bool DpopNonce { get; init; }

    /// <summary><c>--dpop-nonce-lifetime</c>: how many seconds a nonce is current, 1 to 86400; <see langword="null"/> means 300.</summary>
    public int? DpopNonceLifetimeSeconds { get; init; }

    /// <summary><c>--dpop-iat-window</c>: how many seconds a proof's <c>iat</c> may be from the clock, 1 to 3600; <see langword="null"/> means 300.</summary>
    public int? DpopIatWindowSeconds { get; init; }

    /// <summary><c>--dpop-alg</c>: the signature algorithm names a proof may use, each once, in the order given; empty means ES256, PS256 and RS256.</summary>
    public IReadOnlyList<string> DpopAlgorithms { get; init; } = [];

    /// <summary><c>--dpop-seed</c>: makes the DPoP nonces repeatable (ADR-0223 decision 8); <see langword="null"/> means unpredictable. A loosening.</summary>
    public long? DpopSeed { get; init; }

    /// <summary><c>--privacy-pass-issuer</c>: the HTTP servers host a Privacy Pass issuer (ADR-0224 decision 3). Off by default.</summary>
    public bool PrivacyPassIssuer { get; init; }

    /// <summary><c>--privacy-pass-issuer-path</c>: where the issuer takes a <c>TokenRequest</c>, as given; <see langword="null"/> means the default.</summary>
    public string? PrivacyPassIssuerPath { get; init; }

    /// <summary><c>--privacy-pass-issuer-name</c>: the <c>issuer_name</c> of every challenge, as given; <see langword="null"/> means the request's own authority.</summary>
    public string? PrivacyPassIssuerName { get; init; }

    /// <summary><c>--privacy-pass-key</c>: the file holding the issuer's 2048-bit RSA private key as a PEM, as given. Read at start, never while parsing, and never echoed.</summary>
    public string? PrivacyPassKeyFile { get; init; }

    /// <summary><c>--privacy-pass-token-key</c>: the file holding the token key an origin trusts when the issuer is elsewhere, as given. Read at start.</summary>
    public string? PrivacyPassTokenKeyFile { get; init; }

    /// <summary><c>--privacy-pass-seed</c>: makes the issuer key and minted tokens repeatable (ADR-0224 decision 8); <see langword="null"/> means random. A loosening.</summary>
    public long? PrivacyPassSeed { get; init; }

    /// <summary><c>--privacy-pass-type</c> (repeatable): the token types the issuer serves and an origin accepts (ADR-0224 decision 1, BL-2812), without repeats; empty means type 2 only.</summary>
    public IReadOnlyList<int> PrivacyPassTypes { get; init; } = [];

    /// <summary><c>--privacy-pass-voprf-key</c>: the file holding the type 1 issuer's 48-byte secret key as 96 hexadecimal digits, as given. Read at start, never while parsing, and never echoed.</summary>
    public string? PrivacyPassVoprfKeyFile { get; init; }

    /// <summary><c>--ohttp-gateway</c>: the path the HTTP servers host an Oblivious HTTP gateway at (ADR-0215 decision 3), as given; <see langword="null"/> means none.</summary>
    public string? OhttpGatewayPath { get; init; }

    /// <summary>Every <c>--ohttp-relay</c>, in command-line order, at most 16 (ADR-0215 decision 4). None by default.</summary>
    public IReadOnlyList<ObliviousRelayDefinition> OhttpRelays { get; init; } = [];

    /// <summary><c>--ohttp-key</c>: the file holding the gateway's X25519 private key as 64 hexadecimal digits, as given. Read at start, never while parsing, and never echoed.</summary>
    public string? OhttpKeyFile { get; init; }

    /// <summary><c>--ohttp-seed</c>: makes the gateway key (unless <see cref="OhttpKeyFile"/> gives it) and every response nonce repeatable (ADR-0215 decision 8); <see langword="null"/> means random. A loosening.</summary>
    public long? OhttpSeed { get; init; }

    /// <summary><c>--ohttp-relay-insecure</c>: a relay accepts any certificate from an <c>https</c> gateway (ADR-0215 amendment 2). A loosening; off by default.</summary>
    public bool OhttpRelayInsecure { get; init; }

    /// <summary>
    /// <c>--otlp-receiver</c>: the HTTP servers answer OTLP/HTTP exports on <c>/v1/traces</c>, <c>/v1/metrics</c> and <c>/v1/logs</c> and keep
    /// them in the <c>otlp</c> store (ADR-0212 decision 2). Off by default.
    /// </summary>
    public bool OtlpReceiver { get; init; }

    /// <summary>
    /// <c>--otlp-path-prefix</c>: the path before <c>/v1/...</c>, with no trailing <c>/</c> (ADR-0212 decision 2); <see langword="null"/> means
    /// none. Needs <see cref="OtlpReceiver"/>.
    /// </summary>
    public string? OtlpPathPrefix { get; init; }

    /// <summary>
    /// <c>--resumable-uploads</c>: the HTTP servers accept tus and IETF draft resumable uploads (ADR-0221 decision 2). Needs
    /// <see cref="AllowUploads"/>. Off by default.
    /// </summary>
    public bool ResumableUploads { get; init; }

    /// <summary>
    /// <c>--resumable-upload-lifetime</c>: seconds an upload may lie untouched before it expires, 1 to 604800 (ADR-0221 decision 2);
    /// <see langword="null"/> means the default of 3600. Needs <see cref="ResumableUploads"/>.
    /// </summary>
    public int? ResumableUploadLifetimeSeconds { get; init; }

    /// <summary>The paths of every <c>--require-private-token</c>, in command-line order, at most 64 (ADR-0224 decision 2). None by default.</summary>
    public IReadOnlyList<string> RequirePrivateTokenPaths { get; init; } = [];

    /// <summary>
    /// <c>--webdav</c>: lets the HTTP servers answer WebDAV on the served folder: <c>OPTIONS</c>, <c>GET</c>, <c>HEAD</c> and <c>PROPFIND</c>, and under <c>--allow-uploads</c> also <c>PUT</c>, <c>MKCOL</c>, <c>DELETE</c>, <c>COPY</c>, <c>MOVE</c>, <c>PROPPATCH</c>, <c>LOCK</c> and <c>UNLOCK</c> (ADR-0213
    /// decision 3). A loosening, since a <c>PROPFIND</c> lists folders whatever <c>--list-directories</c> says; off by default.
    /// </summary>
    public bool WebDav { get; init; }

    /// <summary>
    /// <c>--control</c>: the listen URL of the test control endpoint, always <c>http</c> on loopback
    /// (ADR-0124 decision 7); null, the default, serves none. The last one given wins.
    /// </summary>
    public ListenUrl? ControlListenUrl { get; init; }

    /// <summary>
    /// <c>--control-token-file</c>: the file whose first line is the control endpoint's bearer token,
    /// as given; none by default. It is given exactly when <see cref="ControlListenUrl"/> is, and it is
    /// read when surl starts serving, not while parsing (ADR-0124 decision 7).
    /// </summary>
    public string? ControlTokenFile { get; init; }

    /// <summary>
    /// <c>--random-seed</c>: the seed, 0 to <see cref="long.MaxValue"/>, for the non-secret identifiers an
    /// instance draws, so a test gets the same ones every run (ADR-0124 decision 6); null, the default, leaves
    /// them unseeded. The last one given wins. Nothing secret is ever drawn from it.
    /// </summary>
    public long? RandomSeed { get; init; }

    /// <summary>
    /// <c>--keytab</c>: the MIT keytab file of Kerberos service keys, as given; none by default.
    /// It is read when surl starts serving, not while parsing (ADR-0057 decision 1).
    /// </summary>
    public string? KeytabFile { get; init; }

    /// <summary>
    /// <c>--allow-anonymous</c>: accept most requests and logins without checking credentials.
    /// Some checks and refusals stay; <c>surl --help --allow-anonymous</c> lists them. Off by
    /// default.
    /// </summary>
    public bool AllowAnonymous { get; init; }

    /// <summary>
    /// <c>--allow-plaintext-auth</c>: accept passwords and tokens over unencrypted connections.
    /// Off by default.
    /// </summary>
    public bool AllowPlaintextAuthentication { get; init; }

    /// <summary>
    /// The <c>--auth</c> words of the last <c>--auth</c>, lower-case and in ADR-0032 section 3's
    /// order; <see langword="null"/> when <c>--auth</c> was not given.
    /// </summary>
    public IReadOnlyList<string>? GivenAuthenticationMethods { get; init; }

    /// <summary>
    /// The authentication methods accepted: <see cref="GivenAuthenticationMethods"/>, or
    /// ADR-0049 section 3's default set (<c>digest</c>, <c>cram-md5</c>, <c>basic</c>, <c>plain</c>,
    /// <c>login</c>, <c>bearer</c>, <c>oauthbearer</c>, <c>xoauth2</c>, <c>external</c> and <c>aws-sigv4</c>) when
    /// <c>--auth</c> was not given (ADR-0032 section 1), in ADR-0032 section 3's order.
    /// </summary>
    public IReadOnlyList<string> AcceptedAuthenticationMethods => GivenAuthenticationMethods ?? DefaultAuthenticationMethods;

    /// <summary>
    /// <c>--self-signed</c>: serve a throwaway self-signed certificate when no <c>--cert</c> is
    /// given. Off by default.
    /// </summary>
    public bool SelfSigned { get; init; }

    /// <summary>
    /// <c>--s3-plaintext</c>: serve every <c>s3</c> listen URL as plain HTTP/1.1, with no TLS and no
    /// certificate (ADR-0108 decision 5). Off by default.
    /// </summary>
    public bool S3Plaintext { get; init; }

    /// <summary>
    /// <c>--az-plaintext</c>: serve every <c>az</c> listen URL as plain HTTP/1.1, with no TLS and no
    /// certificate (ADR-0109 decision 6). Off by default.
    /// </summary>
    public bool AzPlaintext { get; init; }

    /// <summary>
    /// <c>--gs-plaintext</c>: serve every <c>gs</c> listen URL as plain HTTP/1.1, with no TLS and no
    /// certificate (ADR-0110 decision 5). Off by default.
    /// </summary>
    public bool GsPlaintext { get; init; }

    /// <summary>
    /// <c>--oci-plaintext</c>: serve every <c>oci</c> listen URL as plain HTTP/1.1, with no TLS and no
    /// certificate, its token realm <c>http</c> (ADR-0115 decision 6). Off by default.
    /// </summary>
    public bool OciPlaintext { get; init; }

    /// <summary>
    /// <c>--dns-transport</c>: the transports every <c>dns</c> listen URL serves, <c>udp</c>, <c>tcp</c>
    /// and <c>tls</c>, in the order given (ADR-0092 decision 5). <c>udp</c> then <c>tcp</c> by default.
    /// </summary>
    public IReadOnlyList<string> DnsTransports { get; init; } = DefaultDnsTransports;

    /// <summary>
    /// <c>--syslog-transport</c>: the transports of every <c>syslog</c> listen URL, <c>udp</c> and
    /// <c>tcp</c>, in the order given (ADR-0232 decision 2). <c>udp</c> then <c>tcp</c> by default.
    /// </summary>
    public IReadOnlyList<string> SyslogTransports { get; init; } = DefaultSyslogTransports;

    /// <summary>The transports <c>--syslog-transport</c> defaults to; one shared list, so two default command lines are equal.</summary>
    public static readonly IReadOnlyList<string> DefaultSyslogTransports = ["udp", "tcp"];

    /// <summary>
    /// <c>--kafka-fetch-compression</c>: the codec of the record batches the Kafka broker serves to a fetch,
    /// <c>none</c>, <c>gzip</c>, <c>snappy</c>, <c>lz4</c> or <c>zstd</c> (ADR-0105 decision 4). <c>none</c> by default.
    /// </summary>
    public string KafkaFetchCompression { get; init; } = "none";

    /// <summary>
    /// <c>--mqtt-hold-subscription</c>: how many <c>PUBLISH</c> packets end a subscription of an <c>mqtt</c> or
    /// <c>mqtts</c> listener, which is held open for later publishes; 0 sets no count (ADR-0014 Amendment 1).
    /// <see langword="null"/>, the default, holds none.
    /// </summary>
    public int? MqttHoldSubscriptionCount { get; init; }

    /// <summary>
    /// <c>--mqtt5-disconnect-after-retained</c>: the MQTT 5 broker sends <c>DISCONNECT</c> <c>0x00</c> and closes after a
    /// <c>SUBACK</c> and the retained messages it releases (ADR-0093 decision 9). Off by default.
    /// </summary>
    public bool Mqtt5DisconnectAfterRetained { get; init; }

    /// <summary>The transports <c>--dns-transport</c> defaults to; one shared list, so two default command lines are equal.</summary>
    public static readonly IReadOnlyList<string> DefaultDnsTransports = ["udp", "tcp"];

    /// <summary>
    /// The <c>dns</c> listen URLs written with a port, which <c>--dns-transport</c> puts every
    /// transport on (ADR-0092 decision 5); the others take each transport's own default port.
    /// None by default.
    /// </summary>
    public IReadOnlyList<ListenUrl> DnsListenUrlsWithPort { get; init; } = [];

    /// <summary>
    /// The SSH host private key files from every <c>--hostkey</c>, as given, in command-line order:
    /// each one adds a key (ADR-0051 decision 4). None by default.
    /// </summary>
    public IReadOnlyList<string> HostKeyFiles { get; init; } = [];

    /// <summary>
    /// The OpenSSH host certificate files from every <c>--hostcert</c>, as given, in command-line
    /// order (ADR-0051 decision 4). None by default.
    /// </summary>
    public IReadOnlyList<string> HostCertificateFiles { get; init; } = [];

    /// <summary>
    /// <c>--throwaway-hostkey</c>: make a throwaway RSA host key at start when an <c>scp</c> or
    /// <c>sftp</c> URL is served and no <c>--hostkey</c> is given (ADR-0051 decision 4). Off by default.
    /// </summary>
    public bool ThrowawayHostKey { get; init; }

    /// <summary>
    /// The users and <c>authorized_keys</c> files from every <c>--authorized-keys</c>, in
    /// command-line order; no user name is given twice (ADR-0051 decision 6). None by default.
    /// </summary>
    public IReadOnlyList<CommandLineAuthorizedKeys> AuthorizedKeys { get; init; } = [];

    /// <summary>
    /// <c>--allow-weak-ssh-algorithms</c>: also offer ADR-0051 decision 2's weak SSH algorithms.
    /// Off by default.
    /// </summary>
    public bool AllowWeakSshAlgorithms { get; init; }

    /// <summary>
    /// <c>--allow-tcp-forwarding</c>: a logged-in SSH client may open <c>direct-tcpip</c> channels to loopback, and to each
    /// <see cref="TcpForwardingDestinations"/> entry (ADR-0051 Amendment 3). Off by default.
    /// </summary>
    public bool AllowTcpForwarding { get; init; }

    /// <summary>
    /// Every <c>--tcp-forwarding-destination</c> as written, in command-line order, each one <c>SshForwardingRule</c> reads;
    /// none by default.
    /// </summary>
    public IReadOnlyList<string> TcpForwardingDestinations { get; init; } = [];

    /// <summary>
    /// The SSH cipher names of the last <c>--ssh-ciphers</c>, as given and in the order given, the
    /// only ciphers the SSH server offers (ADR-0066); <see langword="null"/> when it was not given.
    /// </summary>
    public IReadOnlyList<string>? SshCiphers { get; init; }

    /// <summary>
    /// The SSH MAC names of the last <c>--ssh-macs</c>, as given and in the order given, the only
    /// MACs the SSH server offers (ADR-0066); <see langword="null"/> when it was not given.
    /// </summary>
    public IReadOnlyList<string>? SshMacs { get; init; }

    /// <summary>
    /// <c>--ws-echo</c>: the WebSocket server echoes every client message instead of sending the
    /// requested path (ADR-0071 decision 4). Off by default.
    /// </summary>
    public bool WsEcho { get; init; }

    /// <summary>
    /// Every <c>--ws-subprotocol</c> name, in command-line order and each once (ADR-0225 decision 3): the subprotocols the WebSocket
    /// server speaks. None by default. Needs a <c>ws</c> or <c>wss</c> listen URL.
    /// </summary>
    public IReadOnlyList<string> WsSubprotocols { get; init; } = [];

    /// <summary>
    /// <c>--ws-subprotocol-required</c>: an upgrade whose offer names no served subprotocol is refused <c>400</c> (ADR-0225 decision 2).
    /// Needs a <see cref="WsSubprotocols"/> name. Off by default.
    /// </summary>
    public bool WsSubprotocolRequired { get; init; }

    /// <summary>
    /// Every <c>--ws-extended-connect</c> version, in command-line order and each once (ADR-0227 decision 3): <c>h2</c> and <c>h3</c>
    /// open a WebSocket by extended CONNECT over HTTP/2 and HTTP/3. None by default. Needs a <c>ws</c> or <c>wss</c> listen URL, and
    /// <c>h3</c> an <c>https</c> one and <see cref="Http3"/>.
    /// </summary>
    public IReadOnlyList<string> WsExtendedConnect { get; init; } = [];

    /// <summary>
    /// <c>--http3</c>: every <c>https</c> listen URL also serves HTTP/3 over QUIC on UDP at the
    /// same address and port, and its HTTP/1.x and HTTP/2 answers carry <c>Alt-Svc</c> (ADR-0082
    /// decision 6). Off by default.
    /// </summary>
    public bool Http3 { get; init; }

    /// <summary>The methods accepted without <c>--auth</c>, in ADR-0032 section 3's order.</summary>
    private static readonly IReadOnlyList<string> DefaultAuthenticationMethods =
        ["digest", "cram-md5", "basic", "plain", "login", "bearer", "oauthbearer", "xoauth2", "external", "aws-sigv4"];

    /// <summary>The methods the proxy accepts without <c>--proxy-auth</c>, in ADR-0032 section 3's order.</summary>
    private static readonly IReadOnlyList<string> DefaultProxyAuthenticationMethods = ["digest", "basic"];
}
