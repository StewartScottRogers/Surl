using System.Security.Authentication;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>
/// What <see cref="SurlServer.StartAsync(SurlServerOptions, CancellationToken)"/> starts: the listen
/// URLs, the content, any other <c>surl</c> option, and what the host provides (ADR-0099, decision 4).
/// Every command-line property is a spelling of the <c>surl</c> option it names, and the options are
/// parsed as <c>surl</c> parses them, so every default is <c>surl</c>'s and the start is validated
/// exactly as <c>surl</c> validates it.
/// </summary>
public sealed class SurlServerOptions
{
    /// <summary>
    /// The listen URLs, as <c>surl</c> takes them (<c>http://127.0.0.1:0</c>,
    /// <c>ftp://127.0.0.1:0</c>), in order; port 0 asks for an ephemeral port. At least one is needed unless <see cref="ConfigFiles"/> or
    /// <see cref="AdditionalArguments"/> is given, which may name listen URLs as <c>surl</c> reads them; if none of the
    /// three then names one, the start throws <see cref="SurlServerStartException"/> with <c>surl</c>'s own refusal.
    /// </summary>
    public IList<string> ListenUrls { get; } = [];

    /// <summary>
    /// The Windows named pipe the one listen URL listens on instead of a TCP port (<c>--named-pipe</c>, ADR-0217), written
    /// as <c>surl</c> reads it: a bare name (<c>surl-test</c>), a full one (<c>\\.\pipe\surl-test</c>), or <c>*</c> to have
    /// a name chosen, which a test then reads from <see cref="SurlServer.BoundNamedPipe"/>. <see langword="null"/>, the
    /// default, listens on TCP. The same refusals as the option hold (one listen URL, a stream scheme, not with
    /// <c>--unix-socket</c>), and off Windows the start is refused as <see cref="SurlServerStartException"/> (exit 45).
    /// </summary>
    public string? NamedPipe { get; set; }

    /// <summary>
    /// The Hyper-V socket or vsock the one listen URL listens on instead of a TCP port (<c>--vm-socket</c>, ADR-0218), written
    /// as <c>surl</c> reads it: <c>hyperv:&lt;vm&gt;:&lt;service&gt;</c> or <c>vsock:&lt;cid&gt;:&lt;port&gt;</c>, with <c>*</c> as a vsock
    /// port the system chooses, which a test then reads from <see cref="SurlServer.BoundVmSocket"/>. <see langword="null"/>, the
    /// default, listens on TCP. The same refusals as the option hold (one listen URL, a stream scheme, not with
    /// <c>--unix-socket</c> or <see cref="NamedPipe"/>), <c>hyperv:</c> off Windows and <c>vsock:</c> off Linux are refused as
    /// <see cref="SurlServerStartException"/> (exit 45), and the <c>any</c> forms, which accept every partition, warn on <see cref="SurlServerOptions.Log"/>.
    /// <c>surl</c> never reads or writes the registry: a Hyper-V service must be registered by the machine's owner first.
    /// </summary>
    public string? VmSocket { get; set; }

    /// <summary>
    /// Whether the <c>dns</c> listener answers Oblivious DNS over HTTPS as a target (<c>--odoh-target</c>, ADR-0222): it serves
    /// the configuration at <c>/.well-known/odohconfigs</c> and opens sealed queries at <c>/dns-query</c>. <see langword="false"/>,
    /// the default, serves neither. It rides the DNS over HTTPS listener, so a test also gives <c>--dns-transport https</c> in
    /// <see cref="AdditionalArguments"/> and turns <see cref="AreExtensionsTurnedOn"/> on; <c>surl</c>'s refusals hold (exit 2
    /// without a <c>dns</c> listen URL serving <c>https</c>, exit 1 while the extended servers are off).
    /// </summary>
    public bool OdohTarget { get; set; }

    /// <summary>
    /// Whether the <c>dns</c> listener relays sealed queries to a target as an Oblivious DoH proxy at <c>/odoh-proxy</c>
    /// (<c>--odoh-proxy</c>, ADR-0222). <see langword="false"/>, the default, serves no proxy. The same refusals as
    /// <see cref="OdohTarget"/> hold.
    /// </summary>
    public bool OdohProxy { get; set; }

    /// <summary>
    /// The target's X25519 private key as 64 hexadecimal digits, with optional white space around it (<c>--odoh-key</c>; the
    /// option names a file, which a test needs none of: the text is read in memory, never from the disk). <see langword="null"/>,
    /// the default, makes a key from the cryptographic source, or from <see cref="OdohSeed"/> when that is given. It is never
    /// written to <see cref="Log"/> or to any exception text. It needs <see cref="OdohTarget"/>; a key <c>surl</c> would refuse
    /// refuses the start with a text that names the file and holds none of the key. An empty or white-space value is an
    /// <see cref="ArgumentException"/>.
    /// </summary>
    public string? OdohKey { get; set; }

    /// <summary>
    /// Makes the target's key (unless <see cref="OdohKey"/> gives it) and every response nonce repeatable
    /// (<c>--odoh-seed</c>, ADR-0222 decision 7), from 0 to 2^63-1; a value <c>surl</c> would refuse refuses the start.
    /// <see langword="null"/>, the default, draws both from the cryptographic source. It is a loosening and warns on
    /// <see cref="Log"/>, and needs <see cref="OdohTarget"/>.
    /// </summary>
    public long? OdohSeed { get; set; }

    /// <summary>
    /// Whether the proxy trusts any target certificate (<c>--odoh-proxy-insecure</c>, ADR-0222 decision 4), as a proxy whose
    /// target is a <c>surl --self-signed</c> listener needs. <see langword="false"/>, the default, checks the certificate. It is a
    /// loosening and warns on <see cref="Log"/>, and needs <see cref="OdohProxy"/>.
    /// </summary>
    public bool OdohProxyInsecure { get; set; }

    /// <summary>
    /// The MASQUE proxy's own address in a CONNECT-IP tunnel (<c>--masque-address</c>, ADR-0216 decision 7), an IPv4 address
    /// such as <c>10.78.0.1</c>. <see langword="null"/>, the default, is <c>10.78.0.1</c>. A value that is no IPv4 address is an
    /// <see cref="ArgumentException"/>; a loopback, unspecified, broadcast, multicast or link-local address, one equal to
    /// <see cref="MasqueClientAddress"/> (given or default), or no <c>masque</c> listen URL refuses the start with <c>surl</c>'s text.
    /// </summary>
    public string? MasqueAddress { get; set; }

    /// <summary>
    /// The address a CONNECT-IP client is assigned (<c>--masque-client-address</c>, ADR-0216 decision 7), an IPv4 address.
    /// <see langword="null"/>, the default, is <c>10.78.0.2</c>. Refused as <see cref="MasqueAddress"/> is.
    /// </summary>
    public string? MasqueClientAddress { get; set; }

    /// <summary>
    /// Whether the HTTP server hosts a Privacy Pass issuer (<c>--privacy-pass-issuer</c>, ADR-0224): it serves the issuer
    /// directory and answers token requests at <see cref="PrivacyPassIssuerPath"/>. <see langword="false"/>, the default, hosts none.
    /// A token request is an anonymous POST, so a test also sets <see cref="AllowAnonymous"/> when the instance has accounts.
    /// </summary>
    public bool PrivacyPassIssuer { get; set; }

    /// <summary>
    /// The absolute path token requests are posted to (<c>--privacy-pass-issuer-path</c>). <see langword="null"/>, the default, is
    /// <c>/privacy-pass/token-request</c>. Needs <see cref="PrivacyPassIssuer"/>; a path <c>surl</c> would refuse refuses the start.
    /// </summary>
    public string? PrivacyPassIssuerPath { get; set; }

    /// <summary>
    /// The issuer name a challenge names (<c>--privacy-pass-issuer-name</c>). <see langword="null"/>, the default, is the request's
    /// own host. Needs <see cref="PrivacyPassIssuer"/> or <see cref="RequirePrivateTokenPaths"/>.
    /// </summary>
    public string? PrivacyPassIssuerName { get; set; }

    /// <summary>
    /// The issuer's 2048-bit RSA private key as PEM text (<c>--privacy-pass-key</c>, a PKCS#8 <c>PRIVATE KEY</c> or a PKCS#1
    /// <c>RSA PRIVATE KEY</c>), held in memory: Surl.Api writes no file and the key is never written to <see cref="Log"/>, an event or
    /// any exception text. <see langword="null"/>, the default, makes a key at start, or from <see cref="PrivacyPassSeed"/> when that
    /// is given. Needs <see cref="PrivacyPassIssuer"/>; an empty value is an <see cref="ArgumentException"/>, a key <c>surl</c> would
    /// refuse refuses the start naming only the in-memory file.
    /// </summary>
    public string? PrivacyPassKey { get; set; }

    /// <summary>
    /// The token key an origin without an issuer trusts (<c>--privacy-pass-token-key</c>) as PEM or base64url text, held in memory as
    /// <see cref="PrivacyPassKey"/> is; it is public. <see langword="null"/>, the default, trusts the issuer's own key. Needs
    /// <see cref="RequirePrivateTokenPaths"/>; an empty value is an <see cref="ArgumentException"/>.
    /// </summary>
    public string? PrivacyPassTokenKey { get; set; }

    /// <summary>
    /// Makes the issuer key (unless <see cref="PrivacyPassKey"/> gives it) and <c>mint_token</c>'s nonces repeatable
    /// (<c>--privacy-pass-seed</c>, ADR-0224 decision 8), from 0 to 2^63-1; a value <c>surl</c> would refuse refuses the start. A
    /// seeded key is guessable, so this is a security loosening and warns on <see cref="Log"/>. Needs <see cref="PrivacyPassIssuer"/>.
    /// </summary>
    public long? PrivacyPassSeed { get; set; }

    /// <summary>
    /// The token types the issuer serves (<c>--privacy-pass-type</c>, once each): 2, blind RSA (RFC 9578 section 6), and 1, private
    /// verification (section 5, RFC 9497's VOPRF). None, the default, serves type 2 only, as before. Type 1 needs
    /// <see cref="PrivacyPassIssuer"/>; a value <c>surl</c> would refuse refuses the start.
    /// </summary>
    public IList<int> PrivacyPassTypes { get; } = [];

    /// <summary>
    /// The type 1 issuer's secret key (<c>--privacy-pass-voprf-key</c>) as 96 hexadecimal digits, held in memory as
    /// <see cref="PrivacyPassKey"/> is and never in any exception text. <see langword="null"/>, the default, makes a key at start, or
    /// from <see cref="PrivacyPassSeed"/> when that is given. Needs type 1 in <see cref="PrivacyPassTypes"/>; an empty value is an
    /// <see cref="ArgumentException"/>, a key <c>surl</c> would refuse refuses the start.
    /// </summary>
    public string? PrivacyPassVoprfKey { get; set; }

    /// <summary>
    /// The paths whose GET needs a Privacy Pass token (<c>--require-private-token</c>, once each; a path ending in <c>/</c> covers
    /// everything beneath it), at most 64 counting any in <see cref="ConfigFiles"/> and <see cref="AdditionalArguments"/>; a request
    /// without a valid token is answered 401 with a <c>PrivateToken</c> challenge, and a token spends once. None by default. May not
    /// hold null.
    /// </summary>
    public IList<string> RequirePrivateTokenPaths { get; } = [];

    /// <summary>
    /// The path the HTTP server hosts an Oblivious HTTP gateway at (<c>--ohttp-gateway</c>, ADR-0215 decision 3), such as
    /// <c>/gateway</c>: it serves its key configuration on <c>GET</c> and opens a sealed request on <c>POST</c>, answering it from this
    /// instance. <see langword="null"/>, the default, hosts none. A path <c>surl</c> would refuse refuses the start.
    /// </summary>
    public string? OhttpGatewayPath { get; set; }

    /// <summary>
    /// The Oblivious HTTP relays the HTTP server hosts (<c>--ohttp-relay</c>, ADR-0215 decision 4), one option each, at most 16: a sealed
    /// request posted at a relay's path is forwarded to its gateway and the answer returned. A relay reaches loopback only, as the
    /// origin connector's allowed-origin rule allows, unless <c>--proxy-allow-origin</c> in <see cref="AdditionalArguments"/> widens it.
    /// None by default. May not hold null.
    /// </summary>
    public IList<SurlObliviousRelay> OhttpRelays { get; } = [];

    /// <summary>
    /// The gateway's X25519 private key as 64 hexadecimal digits (<c>--ohttp-key</c>), held in memory: Surl.Api writes no file and the
    /// key is never written to <see cref="Log"/>, an event or any exception text. <see langword="null"/>, the default, makes a key at
    /// start, or from <see cref="OhttpSeed"/> when that is given. Needs <see cref="OhttpGatewayPath"/>; an empty value is an
    /// <see cref="ArgumentException"/>, a key <c>surl</c> would refuse refuses the start naming only the in-memory file.
    /// </summary>
    public string? OhttpKey { get; set; }

    /// <summary>
    /// Makes the gateway key (unless <see cref="OhttpKey"/> gives it) and every response nonce repeatable (<c>--ohttp-seed</c>, ADR-0215
    /// decision 8), from 0 to 2^63-1; a value <c>surl</c> would refuse refuses the start. A seeded key is guessable, so this is a security
    /// loosening and warns on <see cref="Log"/>. Needs <see cref="OhttpGatewayPath"/>.
    /// </summary>
    public long? OhttpSeed { get; set; }

    /// <summary>
    /// Whether every relay to an <c>https</c> gateway trusts any certificate (<c>--ohttp-relay-insecure</c>); a security loosening that
    /// warns on <see cref="Log"/>. <see langword="false"/>, the default, checks the certificate. Needs an <see cref="OhttpRelays"/> entry
    /// with an <c>https</c> gateway URL.
    /// </summary>
    public bool OhttpRelayInsecure { get; set; }

    /// <summary>
    /// The WireGuard peer's private key, base64 of 32 bytes (<c>--wireguard-private-key</c>, ADR-0219 decision 7), held in memory: Surl.Api writes no file
    /// and the key is never written to <see cref="Log"/>, an event or any exception text. <see langword="null"/>, the default, makes a key at start;
    /// <see cref="SurlServer.WireGuardPublicKey"/> and the <c>wireguard public key:</c> status line then name its public key. An empty value is an
    /// <see cref="ArgumentException"/>; a key <c>surl</c> would refuse refuses the start naming only the in-memory file. Needs a <c>wireguard</c> listen URL.
    /// </summary>
    public string? WireGuardPrivateKey { get; set; }

    /// <summary>
    /// The clients the WireGuard peer allows (<c>--wireguard-peer</c>, with <c>--wireguard-preshared-key</c> for a client that has one), at most 64.
    /// None by default; <c>surl</c> refuses a peer without one unless <see cref="WireGuardAcceptAnyPeer"/> is on. May not hold null.
    /// </summary>
    public IList<SurlWireGuardPeer> WireGuardPeers { get; } = [];

    /// <summary>
    /// The peer's own tunnel address (<c>--wireguard-address</c>), where a listen URL of that host binds inside the tunnel; <see langword="null"/>, the
    /// default, is <c>10.77.0.1</c>. An empty value is an <see cref="ArgumentException"/>; <c>surl</c> refuses a loopback or other unusable address.
    /// </summary>
    public string? WireGuardAddress { get; set; }

    /// <summary>The tunnel MTU (<c>--wireguard-mtu</c>), 576 to 1500; <see langword="null"/>, the default, is 1420. <c>surl</c> refuses a value outside the range.</summary>
    public int? WireGuardMtu { get; set; }

    /// <summary>
    /// Whether any client key opens a tunnel (<c>--wireguard-accept-any-peer</c>); a security loosening that warns. An unlisted client has no
    /// preshared key and no address limit. <see langword="false"/>, the default, lists each client in <see cref="WireGuardPeers"/>.
    /// </summary>
    public bool WireGuardAcceptAnyPeer { get; set; }

    /// <summary>
    /// Makes the peer's generated key, ephemeral keys, sender indexes and cookie secrets repeatable (<c>--wireguard-seed</c>, ADR-0219 decision 8), from 0 to
    /// 2^63-1; a security loosening that warns on <see cref="Log"/>, since a seeded key is guessable. <see langword="null"/> is the default.
    /// </summary>
    public long? WireGuardSeed { get; set; }

    /// <summary>
    /// Whether the WebSocket server echoes every client message back instead of sending the path's content (<c>--ws-echo</c>). A
    /// subprotocol named in <see cref="WebSocketSubprotocols"/> speaks its own protocol instead. <see langword="false"/> is the
    /// default. Needs a <c>ws</c> or <c>wss</c> listen URL.
    /// </summary>
    public bool WebSocketEcho { get; set; }

    /// <summary>
    /// The WebSocket subprotocols the server speaks (<c>--ws-subprotocol</c>, once each, ADR-0225): <c>graphql-transport-ws</c>,
    /// <c>wamp.2.json</c> or <c>v12.stomp</c>, exactly as written. An upgrade offering one is answered <c>101</c> naming it. Empty by
    /// default, so the <c>101</c> names none. May not hold null; <c>surl</c> refuses any other name, or any without a <c>ws</c> or
    /// <c>wss</c> listen URL.
    /// </summary>
    public IList<string> WebSocketSubprotocols { get; } = [];

    /// <summary>
    /// Whether an upgrade whose offer names no served subprotocol is refused <c>400</c> (<c>--ws-subprotocol-required</c>, ADR-0225).
    /// <see langword="false"/> is the default, which upgrades without a subprotocol. Needs <see cref="WebSocketSubprotocols"/>;
    /// <c>surl</c> refuses it otherwise.
    /// </summary>
    public bool RequireWebSocketSubprotocol { get; set; }

    /// <summary>
    /// The HTTP versions a WebSocket may also open over by extended CONNECT (<c>--ws-extended-connect</c>, once each, ADR-0227): <c>h2</c>
    /// (RFC 8441) or <c>h3</c> (RFC 9220), exactly as written. Empty by default, so a WebSocket opens by HTTP/1.1 <c>Upgrade</c> only. May
    /// not hold null; <c>surl</c> refuses any other value, any without a <c>ws</c> or <c>wss</c> listen URL, and <c>h3</c> without an
    /// <c>https</c> listen URL and <c>--http3</c> in the same instance (<c>--http3</c> may come in <see cref="AdditionalArguments"/>).
    /// </summary>
    public IList<string> WebSocketExtendedConnect { get; } = [];

    /// <summary>
    /// The compression dictionaries the HTTP server serves (<c>--compression-dictionary</c>, ADR-0214 decision 9), one option each, at
    /// most 16: the file at a dictionary's path is answered with <c>Use-As-Dictionary</c>, and a request that fits its match and names
    /// its SHA-256 in <c>Available-Dictionary</c> is answered <c>dcz</c> or <c>dcb</c> when <c>Accept-Encoding</c> offers it (RFC 9842).
    /// The dictionary and the pages are ordinary files: seed them through <see cref="Files"/> or a directory. None by default. May not
    /// hold null, an empty path, or a match destination that is empty or holds a comma; every other refusal is <c>surl</c>'s.
    /// </summary>
    public IList<SurlCompressionDictionary> CompressionDictionaries { get; } = [];

    /// <summary>
    /// The test's own protocol servers (ADR-0124, decision 2), each served on every listen URL in
    /// <see cref="ListenUrls"/> that names its scheme, written <c>scheme://host:port</c> with the port (0 for an
    /// ephemeral one); none by default. Add only: a scheme an original or extended server claims, turned on or not,
    /// or one given twice, is an <see cref="ArgumentException"/> at start. A custom scheme may scope a fault rule in
    /// <see cref="Faults"/> or <see cref="SurlServerFaults.Add"/>, except an <c>error</c> rule, but not one in
    /// <see cref="AdditionalArguments"/>. May not hold null.
    /// </summary>
    public IList<SurlProtocolServer> ProtocolServers { get; } = [];

    /// <summary>
    /// The test's own stores (ADR-0200, decision 4), added beside the built-in ones and reset, snapshotted and restored
    /// with them by name; none by default. Add only: a built-in store's name, a name given twice, a store that depends on
    /// one no store registers or a store made with another name than its registration's is an
    /// <see cref="ArgumentException"/> at start, before anything binds. May not hold null.
    /// </summary>
    public IList<SurlStoreRegistration> Stores { get; } = [];

    /// <summary>
    /// The data directory served and its service state kept in (<c>--directory</c>, ADR-0031), or
    /// <see langword="null"/> to serve <see cref="Files"/> in memory. Not set together with
    /// <see cref="Files"/>.
    /// </summary>
    public string? DataDirectory { get; set; }

    /// <summary>
    /// The files served in memory when no <see cref="DataDirectory"/> is given: each key a path
    /// relative to the served root, its segments separated by <c>/</c>, each value the file's bytes.
    /// A path may not be empty, start with <c>/</c>, hold an empty, <c>.</c> or <c>..</c> segment, a
    /// <c>\</c> or a <c>:</c>, or name a directory another path is inside.
    /// </summary>
    public IDictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);

    /// <summary>Accepts uploads into served files (<c>--allow-uploads</c>); off by default.</summary>
    public bool AllowUploads { get; set; }

    /// <summary>Answers directory listings (<c>--list-directories</c>); off by default.</summary>
    public bool ListDirectories { get; set; }

    /// <summary>
    /// Lets the HTTP servers answer WebDAV <c>OPTIONS</c>, <c>GET</c>, <c>HEAD</c> and <c>PROPFIND</c> (<c>--webdav</c>, ADR-0213; off by
    /// default). A loosening: a <c>PROPFIND</c> of <c>Depth: 1</c> lists a folder whatever <see cref="ListDirectories"/> says, so
    /// a start without <see cref="ListDirectories"/> warns in <see cref="Log"/>. Under <see cref="AllowUploads"/> they also answer <c>PUT</c>, <c>MKCOL</c>, <c>DELETE</c>, <c>COPY</c>, <c>MOVE</c>, <c>PROPPATCH</c>, <c>LOCK</c> and <c>UNLOCK</c>.
    /// </summary>
    public bool WebDav { get; set; }

    /// <summary>
    /// Makes the HTTP servers (HTTP/1.x, HTTP/2 and HTTP/3 share one receiver) answer an OTLP/HTTP export posted to
    /// <c>/v1/traces</c>, <c>/v1/metrics</c> or <c>/v1/logs</c> under <see cref="OtlpPathPrefix"/> (<c>--otlp-receiver</c>, ADR-0212;
    /// off by default). What was posted is read back from the <c>otlp</c> store with
    /// <see cref="SurlServer.RunStoreOperationAsync"/> (<c>read_spans</c>, <c>read_metrics</c>, <c>read_logs</c>, <c>list_exports</c>).
    /// Needs an <c>http</c> or <c>https</c> listen URL; the login still applies, so a test sets <see cref="AllowAnonymous"/>.
    /// </summary>
    public bool OtlpReceiver { get; set; }

    /// <summary>
    /// The path the three OTLP paths sit under (<c>--otlp-path-prefix</c>, ADR-0212), for an exporter whose base URL has a path such
    /// as <c>/otel</c>; <see langword="null"/> is none. It starts with <c>/</c>, holds only printable ASCII with no <c>?</c>, <c>#</c>,
    /// <c>%</c> or <c>..</c> segment, and is at most 128 bytes; a trailing <c>/</c> is dropped. Needs <see cref="OtlpReceiver"/>. A
    /// prefix refused by those rules, or given without the receiver, is an <see cref="ArgumentException"/> at start.
    /// </summary>
    public string? OtlpPathPrefix { get; set; }

    /// <summary>
    /// Makes the HTTP and HTTP/3 servers accept tus 1.0.0 and IETF draft resumable uploads (<c>--resumable-uploads</c>, ADR-0221; off by
    /// default): a client creates an upload, appends to it in <c>PATCH</c>es, reads the offset with <c>HEAD</c> and resumes after a
    /// break, and the finished file lands in the content store. Needs <see cref="AllowUploads"/>; without it, start throws an
    /// <see cref="ArgumentException"/>. Uploads in progress are read, seeded and cancelled through the <c>uploads</c> store with
    /// <see cref="SurlServer.RunStoreOperationAsync"/>, and a test breaks one on purpose with
    /// <see cref="SurlFault.AfterReceivedBytes"/> on a <c>drop</c> rule scoped to <c>command=PATCH</c>.
    /// </summary>
    public bool ResumableUploads { get; set; }

    /// <summary>
    /// Seconds an upload may lie untouched before it expires (<c>--resumable-upload-lifetime</c>, ADR-0221), from 1 to 604800;
    /// <see langword="null"/> is the default, 3600. Needs <see cref="ResumableUploads"/>; a value outside the range, or one given
    /// without it, is an <see cref="ArgumentException"/> at start.
    /// </summary>
    public int? ResumableUploadLifetimeSeconds { get; set; }

    /// <summary>Follows links that stay in the served root (<c>--follow-symlinks</c>); off by default.</summary>
    public bool FollowSymlinks { get; set; }

    /// <summary>
    /// Turns on the content store's own links a peer makes (<c>--allow-peer-links</c>, ADR-0242), kept as records and never as
    /// links on the host; off by default, and a start that turns it on warns in <see cref="Log"/>. With
    /// <see cref="AllowUploads"/> too, SFTP's <c>SYMLINK</c> makes a link; with this off it is answered <c>OP_UNSUPPORTED</c>.
    /// </summary>
    public bool AllowPeerLinks { get; set; }

    /// <summary>
    /// Reads a PROXY protocol header first on each connection and believes the client address it claims
    /// (<c>--haproxy-protocol</c>, ADR-0239); off by default, and a start that turns it on warns in <see cref="Log"/>.
    /// Every connection must then start with the header, and whoever can reach a listener can claim any address.
    /// </summary>
    public bool HaproxyProtocol { get; set; }

    /// <summary>Serves names that start with a dot (<c>--serve-dot-files</c>); off by default.</summary>
    public bool ServeDotFiles { get; set; }

    /// <summary>
    /// The accounts a client may log in as (<c>--user</c>, ADR-0032 section 1), in order; none by
    /// default. A user name may not hold <c>:</c>.
    /// </summary>
    public IList<SurlAccount> Accounts { get; } = [];

    /// <summary>
    /// The accounts file read at start (<c>--user-file</c>), or <see langword="null"/>, the default,
    /// for none. A malformed line refuses the start with <see cref="Protocol.Abstractions.SurlExitCode.FailedInit"/>
    /// naming the line, an unreadable file with <see cref="Protocol.Abstractions.SurlExitCode.CouldNotReadFile"/>.
    /// </summary>
    public string? UserFile { get; set; }

    /// <summary>
    /// The authentication methods accepted and offered (<c>--auth</c>, given once with the words joined
    /// by commas), or empty, the default, for <c>surl</c>'s default set.
    /// Assigning <see langword="null"/> leaves it empty.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public IList<string> AuthenticationMethods
    {
        get;
        set => field = value ?? [];
    } = [];

    /// <summary>
    /// Accepts most requests and logins without checking credentials (<c>--allow-anonymous</c>, warns on
    /// start); off by default. Some checks and refusals stay, as <c>surl --help --allow-anonymous</c> says.
    /// </summary>
    public bool AllowAnonymous { get; set; }

    /// <summary>Accepts passwords sent over an unencrypted connection (<c>--allow-plaintext-auth</c>, warns on start); off by default.</summary>
    public bool AllowPlaintextAuthentication { get; set; }

    /// <summary>
    /// The loopback listen URL of the control endpoint for a non-.NET part of the suite (<c>--control</c>, warns on
    /// start), such as <c>http://127.0.0.1:0</c>, or <see langword="null"/>, the default, for no endpoint. Needs
    /// <see cref="ControlTokenFile"/>; the bound URL is <see cref="SurlServer.ControlUrl"/>.
    /// </summary>
    public string? ControlListenUrl { get; set; }

    /// <summary>
    /// The file holding the control endpoint's bearer token (<c>--control-token-file</c>), or <see langword="null"/>,
    /// the default, for none. Given only with <see cref="ControlListenUrl"/>.
    /// </summary>
    public string? ControlTokenFile { get; set; }

    /// <summary>The server certificate file (<c>--cert</c>), or <see langword="null"/>, the default, for none.</summary>
    public string? CertificateFile { get; set; }

    /// <summary>The private key file for <see cref="CertificateFile"/> (<c>--key</c>), or <see langword="null"/>, the default, for the key in the certificate file.</summary>
    public string? KeyFile { get; set; }

    /// <summary>
    /// The lowest TLS version accepted (<c>--tlsv1.0</c> to <c>--tlsv1.3</c>), or <see langword="null"/>, the default,
    /// for <c>surl</c>'s TLS 1.2. Only <see cref="SslProtocols.Tls"/>, <see cref="SslProtocols.Tls11"/>,
    /// <see cref="SslProtocols.Tls12"/> and <see cref="SslProtocols.Tls13"/> are allowed; any other value is misuse.
    /// A lowest above <see cref="HighestTlsVersion"/> is <c>surl</c>'s own refusal.
    /// </summary>
    public SslProtocols? LowestTlsVersion { get; set; }

    /// <summary>The highest TLS version accepted (<c>--tls-max</c>), or <see langword="null"/>, the default, for <c>surl</c>'s TLS 1.3. The same values as <see cref="LowestTlsVersion"/> are allowed.</summary>
    public SslProtocols? HighestTlsVersion { get; set; }

    /// <summary>The format of <see cref="CertificateFile"/> (<c>--cert-type</c>: <c>PEM</c>, <c>DER</c> or <c>P12</c>), or <see langword="null"/>, the default, for <c>surl</c>'s PEM. Any other word is <c>surl</c>'s refusal.</summary>
    public string? CertificateType { get; set; }

    /// <summary>The format of <see cref="KeyFile"/> (<c>--key-type</c>: <c>PEM</c> or <c>DER</c>), or <see langword="null"/>, the default, for <c>surl</c>'s PEM. Any other word is <c>surl</c>'s refusal.</summary>
    public string? KeyType { get; set; }

    /// <summary>The largest HTTP or RTSP request head accepted, in bytes (<c>--max-request-head</c>), or <see langword="null"/>, the default, for <c>surl</c>'s 100 KiB. A value below 1 is misuse.</summary>
    public long? MaxRequestHeadBytes { get; set; }

    /// <summary>The passphrase of the key file and host key files (<c>--pass</c>), or <see langword="null"/>, the default, for none.</summary>
    public string? KeyPassphrase { get; set; }

    /// <summary>Serves a throwaway self-signed certificate when no certificate file is given (<c>--self-signed</c>, warns on start); off by default.</summary>
    public bool SelfSigned { get; set; }

    /// <summary>The CA certificates client certificates are verified against (<c>--cacert</c>), or <see langword="null"/>, the default, for none.</summary>
    public string? CaCertificateFile { get; set; }

    /// <summary>
    /// The Encrypted Client Hello key files in RFC 9934 PEM form (<c>--ech-key</c>), in order; none by default. The TLS
    /// listeners then serve ECH (ADR-0240). A file that cannot serve refuses the start with
    /// <see cref="Protocol.Abstractions.SurlExitCode.CertificateProblem"/>.
    /// </summary>
    public IList<string> EchKeyFiles { get; } = [];

    /// <summary>
    /// The public name of a throwaway Encrypted Client Hello key made at start (<c>--throwaway-ech-key</c>), so a test
    /// needs no key file, or <see langword="null"/>, the default, for none. Not with <see cref="EchKeyFiles"/>.
    /// <see cref="SurlServer.EchConfigListBase64"/> is what the client is given.
    /// </summary>
    public string? ThrowawayEchKeyPublicName { get; set; }

    /// <summary>The SSH host private key files (<c>--hostkey</c>), in order; none by default.</summary>
    public IList<string> HostKeyFiles { get; } = [];

    /// <summary>Makes a throwaway SSH host key at start when no host key file is given (<c>--throwaway-hostkey</c>, warns on start); off by default.</summary>
    public bool ThrowawayHostKey { get; set; }

    /// <summary>
    /// Lets a logged-in SSH client open <c>direct-tcpip</c> channels to loopback (<c>--allow-tcp-forwarding</c>, ADR-0051
    /// Amendment 3, warns on start), so an SSH server here is a bastion to a loopback service; off by default.
    /// </summary>
    public bool AllowTcpForwarding { get; set; }

    /// <summary>
    /// The destinations beside loopback a logged-in SSH client may open channels to (<c>--tcp-forwarding-destination</c>,
    /// once each, in order; <c>*</c>, <c>host</c>, <c>host:port</c>, <c>10.1.0.0/16:443</c>, <c>[::1]:8000-8100</c>), each
    /// warned on start. A listed name allows no address: the addresses it resolves to are reached only when they are
    /// loopback or listed too. None by default. Needs <see cref="AllowTcpForwarding"/>: a list without it is refused with
    /// <c>surl</c>'s exit code and text, as is a text that is not a destination. A null item is an
    /// <see cref="ArgumentException"/>; assigning <see langword="null"/> leaves it empty.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public IReadOnlyList<string> TcpForwardingDestinations
    {
        get;
        set => field = value ?? [];
    } = [];

    /// <summary>Connections at once across all listeners (<c>--max-connections</c>), or <see langword="null"/>, the default, for <c>surl</c>'s 1024.</summary>
    public int? MaxConnections { get; set; }

    /// <summary>Connections at once from one address (<c>--max-connections-per-address</c>), or <see langword="null"/>, the default, for <c>surl</c>'s 100.</summary>
    public int? MaxConnectionsPerAddress { get; set; }

    /// <summary>
    /// How long an exchange may sit idle (<c>--idle-timeout</c>), or <see langword="null"/>, the
    /// default, for <c>surl</c>'s 120 seconds. <see cref="TimeSpan.Zero"/> and
    /// <see cref="Timeout.InfiniteTimeSpan"/> mean no limit, as <c>0</c> does; any other negative
    /// duration is misuse.
    /// </summary>
    public TimeSpan? IdleTimeout { get; set; }

    /// <summary>
    /// The longest time one exchange may take (<c>--max-time</c>), or <see langword="null"/>, the
    /// default, for <c>surl</c>'s 3600 seconds. <see cref="TimeSpan.Zero"/> and
    /// <see cref="Timeout.InfiniteTimeSpan"/> mean no limit, as <c>0</c> does; any other negative
    /// duration is misuse.
    /// </summary>
    public TimeSpan? MaxTime { get; set; }

    /// <summary>
    /// How long stopping or disposing the server waits for exchanges still open, such as a connection a client
    /// keeps alive, before cancelling them (<c>--shutdown-grace</c>, ADR-0237), or <see langword="null"/>, the
    /// default, for <c>surl</c>'s 5 seconds. <see cref="TimeSpan.Zero"/> cancels them at once, which a test that
    /// is done with its server wants. Any negative duration is misuse, <see cref="Timeout.InfiniteTimeSpan"/>
    /// included.
    /// </summary>
    public TimeSpan? ShutdownGracePeriod { get; set; }

    /// <summary>The largest upload accepted, in bytes (<c>--max-filesize</c>), or <see langword="null"/>, the default, for <c>surl</c>'s 100 MiB.</summary>
    public long? MaxFileSize { get; set; }

    /// <summary>
    /// The seed for the non-secret identifiers this server draws (<c>--random-seed</c>, ADR-0124 decision 6), 0 to
    /// <see cref="long.MaxValue"/>, or <see langword="null"/>, the default, for none, so nothing is seeded. Two servers
    /// started with the same seed draw the same identifiers. A seed <c>surl</c> would refuse refuses the start with its text.
    /// </summary>
    public long? RandomSeed { get; set; }

    /// <summary>
    /// The fault rules the server starts with (<c>--fault</c>, once each, in order; ADR-0124 decision 4), numbered
    /// <c>f1</c>, <c>f2</c> ... in <see cref="SurlServer.Faults"/>; none by default. Any rule writes <c>surl</c>'s
    /// <c>--fault</c> warning to <see cref="Log"/>, and a rule <c>surl</c> would refuse refuses the start with its
    /// text. May not hold null.
    /// </summary>
    public IList<SurlFault> Faults { get; } = [];

    /// <summary>
    /// The groups of accounts (<c>--group</c>, once each, in order; BL-668, ADR-0101 decision 4), each item as
    /// <c>surl</c> reads the option's value: <c>&lt;name&gt;=&lt;member&gt;,...</c>. None by default.
    /// </summary>
    public IList<string> Groups { get; } = [];

    /// <summary>The domains mail is served for (<c>--mail-domain</c>, once each); none by default, so the domain is ignored.</summary>
    public IList<string> MailDomains { get; } = [];

    /// <summary>
    /// The mailboxes and their logins (<c>--mailbox</c>, once each): <c>&lt;address&gt;:&lt;password&gt;[;...]</c>, where <c>folders=&lt;name&gt;[=&lt;use&gt;],...</c> creates folders with an RFC 6154 use.
    /// None by default. A mailbox holds a password, so it is never written to the log.
    /// </summary>
    public IList<string> Mailboxes { get; } = [];

    /// <summary>The CSV files mailboxes are read from at start (<c>--mailbox-file</c>, once each); none by default.</summary>
    public IList<string> MailboxFiles { get; } = [];

    /// <summary>The forwarded addresses (<c>--mail-alias</c>, once each): <c>&lt;alias&gt;=&lt;to&gt;,...</c>; none by default.</summary>
    public IList<string> MailAliases { get; } = [];

    /// <summary>The catch-all addresses (<c>--mail-catch-all</c>, once each): <c>&lt;domain&gt;=&lt;to&gt;</c>; none by default, so mail to an unknown address is discarded.</summary>
    public IList<string> MailCatchAlls { get; } = [];

    /// <summary>Whether each stored copy of a message begins with a <c>Delivered-To: &lt;address&gt;</c> line (<c>--mail-delivered-to</c>), whether SMTP or <see cref="SurlServerMail.DeliverAsync"/> delivered it; false by default, so stored bytes are as handed over.</summary>
    public bool MailDeliveredTo { get; set; }

    /// <summary>The shared IMAP folders (<c>--shared-folder</c>, once each): <c>&lt;name&gt;=&lt;who&gt;,...</c>; none by default.</summary>
    public IList<string> SharedFolders { get; } = [];

    /// <summary>The folders served as shares (<c>--share</c>, once each): <c>&lt;name&gt;=&lt;path&gt;[;...]</c>; none by default, so there is one served root.</summary>
    public IList<string> Shares { get; } = [];

    /// <summary>The share grants (<c>--share-access</c>, once each): <c>&lt;share&gt;=&lt;member&gt;:&lt;r/rw&gt;,...</c>; none by default, so a share is open.</summary>
    public IList<string> ShareAccess { get; } = [];

    /// <summary>The buckets mapped to paths (<c>--bucket</c>, once each): <c>&lt;name&gt;=&lt;path&gt;</c>; none by default.</summary>
    public IList<string> Buckets { get; } = [];

    /// <summary>The declared message topics (<c>--topic</c>, once each): <c>&lt;filter&gt;[;...]</c>; none by default.</summary>
    public IList<string> Topics { get; } = [];

    /// <summary>The named message queues (<c>--queue</c>, once each): <c>&lt;name&gt;[;durable]</c>; none by default.</summary>
    public IList<string> Queues { get; } = [];

    /// <summary>The topic aliases (<c>--topic-map</c>, once each): <c>&lt;scheme&gt;:&lt;name&gt;=&lt;scheme&gt;:&lt;name&gt;</c>; none by default, so the default name mapping applies.</summary>
    public IList<string> TopicMaps { get; } = [];

    /// <summary>The topic grants (<c>--topic-access</c>, once each): <c>&lt;filter&gt;=&lt;member&gt;:&lt;right&gt;,...</c>; none by default, so every caller may publish and subscribe.</summary>
    public IList<string> TopicAccess { get; } = [];

    /// <summary>
    /// The cookies set on HTTP/1.x, HTTP/2 and HTTP/3 replies (<c>--set-cookie</c>, once each, in order; ADR-0189), each item as
    /// <c>surl</c> reads the option's value:
    /// <c>name=value[;Attribute[=value]]...[;on-path=/prefix][;on-listener=&lt;listen URL&gt;]</c>. None by default.
    /// <c>surl</c>'s limit of 64 also counts any <c>--set-cookie</c> in <see cref="ConfigFiles"/> and
    /// <see cref="AdditionalArguments"/>, and a cookie <c>surl</c> would refuse refuses the start with its text. A cookie
    /// a client sends back over HTTP/1.x, HTTP/2 or HTTP/3 is a <see cref="SurlEventKind.CookieReceived"/> event
    /// whether or not any is set. May not hold null.
    /// </summary>
    public IList<string> Cookies { get; } = [];

    /// <summary>
    /// The fields every matching HTTP answer carries besides its own (<c>--add-header</c>, once per item, in order;
    /// ADR-0209), each item as <c>surl</c> reads the option's value: <c>&lt;path pattern&gt;=&lt;Name&gt;: &lt;value&gt;</c>, for
    /// example <c>*=Repr-Digest: sha-256=:AAAA:</c>. None by default. A item <c>surl</c> would refuse refuses the start
    /// with its text. May not hold null.
    /// </summary>
    public IList<string> ResponseHeaders { get; } = [];

    /// <summary>
    /// The client-hint requests the HTTP servers make (<c>--accept-ch</c>, once each, in order; ADR-0226 decision 12), each item as
    /// <c>surl</c> reads the option's value: <c>&lt;path pattern&gt;=&lt;hint&gt;[,&lt;hint&gt;...]</c>, for example
    /// <c>/=Sec-CH-UA-Mobile</c>. A matching response carries <c>Accept-CH</c>. None by default. A item <c>surl</c> would refuse
    /// refuses the start with its text. May not hold null.
    /// </summary>
    public IList<string> AcceptClientHints { get; } = [];

    /// <summary>
    /// The critical client hints the HTTP servers name (<c>--critical-ch</c>, once each, in order; ADR-0226 decision 12), each item
    /// <c>&lt;path pattern&gt;=&lt;hint&gt;[,&lt;hint&gt;...]</c> as <c>surl</c> reads the option's value. None by default. A item
    /// <c>surl</c> would refuse refuses the start with its text. May not hold null.
    /// </summary>
    public IList<string> CriticalClientHints { get; } = [];

    /// <summary>
    /// The files the HTTP servers choose by a request header (<c>--vary</c>, once each, in order; ADR-0226 decision 12), each item
    /// <c>&lt;path pattern&gt;=&lt;Field&gt;:&lt;value&gt;=&lt;file&gt;</c> as <c>surl</c> reads the option's value, for example
    /// <c>/=Sec-CH-UA-Mobile:?1=mobile.html</c>; the response carries <c>Vary</c>. None by default. A item <c>surl</c> would refuse
    /// refuses the start with its text. May not hold null.
    /// </summary>
    public IList<string> ClientHintVariants { get; } = [];

    /// <summary>
    /// The OAuth 2.0 clients that may ask the HTTP server's token endpoint for a client credentials token
    /// (<c>--oauth2-client id:secret</c>, once each, in order; ADR-0211). None by default; giving one turns the provider on.
    /// A secret is never written to <see cref="Log"/> or to any exception text, and <see cref="SurlOAuth2Client.ToString"/>
    /// omits it. A client <c>surl</c> would refuse (an empty or over-long id or secret, a duplicate id, a 65th) refuses the
    /// start with its text. A null item, a null id or secret, or an id with <c>:</c> is an <see cref="ArgumentException"/>.
    /// </summary>
    public IList<SurlOAuth2Client> OAuth2Clients { get; } = [];

    /// <summary>
    /// The path of the token endpoint (<c>--oauth2-token-path</c>), or <see langword="null"/>, the default, for
    /// <c>/oauth2/token</c>. A path <c>surl</c> would refuse, or any path with no <see cref="OAuth2Clients"/>, refuses the start
    /// with its text.
    /// </summary>
    public string? OAuth2TokenPath { get; set; }

    /// <summary>
    /// How long a token lives (<c>--oauth2-token-lifetime</c>), counted on <see cref="TimeProvider"/>, or
    /// <see langword="null"/>, the default, for one hour. A whole number of seconds is needed (a fraction of a second is an
    /// <see cref="ArgumentException"/>); one outside 1 second to 365 days, or any with no <see cref="OAuth2Clients"/>, refuses
    /// the start with <c>surl</c>'s text.
    /// </summary>
    public TimeSpan? OAuth2TokenLifetime { get; set; }

    /// <summary>
    /// Lets the provider answer on a plain <c>http</c> listen URL (<c>--oauth2-allow-http</c>, warns on start): a peer on the
    /// network can then read every secret and token. Off by default, so an <see cref="OAuth2Clients"/> entry on a plain
    /// <c>http</c> listen URL refuses the start. A test on loopback sets it.
    /// </summary>
    public bool OAuth2AllowPlainHttp { get; set; }

    /// <summary>
    /// Whether every token the server takes, a <see cref="Accounts"/> entry with an empty user name or one the OAuth 2.0 provider
    /// issued, is taken only as <c>Authorization: DPoP &lt;token&gt;</c> with one valid <c>DPoP</c> proof, and a replayed proof is
    /// refused with <c>invalid_dpop_proof</c> (<c>--dpop-required</c>, RFC 9449, ADR-0223). A Bearer token is refused. It only
    /// tightens what a token needs, so it widens nothing and does not warn. <see langword="false"/>, the default, takes Bearer
    /// tokens as before. Needs a token to take: <c>surl</c> would refuse the start without an account holding a token or an
    /// <see cref="OAuth2Clients"/> or <see cref="OAuth2PublicClients"/> entry, and that refusal refuses the start.
    /// </summary>
    public bool DpopRequired { get; set; }

    /// <summary>
    /// The key thumbprints a DPoP-bound token may be proven with (<c>--dpop-bind</c>, once each, RFC 7638; ADR-0223): 43 characters of base64url, at most 16.
    /// Empty by default, so any key proves a token. May not hold null; <c>surl</c> refuses a malformed thumbprint, or any without <see cref="DpopRequired"/>.
    /// </summary>
    public IList<string> DpopBind { get; } = [];

    /// <summary>
    /// Whether the server demands a DPoP server nonce (<c>--dpop-nonce</c>): a proof without the current nonce is refused with <c>use_dpop_nonce</c> and a fresh one.
    /// <see langword="false"/>, the default, asks for none. Needs <see cref="DpopRequired"/>; <c>surl</c> refuses the start without it.
    /// </summary>
    public bool DpopNonce { get; set; }

    /// <summary>The seconds a DPoP nonce stays current (<c>--dpop-nonce-lifetime</c>), 1 to 86400; <see langword="null"/>, the default, is 300. Needs <see cref="DpopNonce"/>; <c>surl</c> refuses any other value.</summary>
    public int? DpopNonceLifetimeSeconds { get; set; }

    /// <summary>The seconds a proof's <c>iat</c> may differ from the server's clock (<c>--dpop-iat-window</c>), 1 to 3600; <see langword="null"/> keeps the default. Needs <see cref="DpopRequired"/>; <c>surl</c> refuses any other value.</summary>
    public int? DpopIatWindowSeconds { get; set; }

    /// <summary>
    /// The signature algorithms a proof may use (<c>--dpop-alg</c>, once each): <c>ES256</c>, <c>PS256</c> or <c>RS256</c>, upper case. Empty by default, which allows all three.
    /// May not hold null; <c>surl</c> refuses any other name, or any without <see cref="DpopRequired"/>.
    /// </summary>
    public IList<string> DpopAlgorithms { get; } = [];

    /// <summary>Makes the DPoP nonces repeatable (<c>--dpop-seed</c>, warns); <see langword="null"/>, the default, makes them unpredictable. Needs <see cref="DpopNonce"/>; <c>surl</c> refuses it otherwise.</summary>
    public long? DpopSeed { get; set; }

    /// <summary>
    /// The ids of the public OAuth 2.0 clients, which hold no secret and use the authorization code grant with PKCE or the
    /// device grant (<c>--oauth2-public-client</c>, once each, in order; ADR-0211 decision 4). None by default; giving one
    /// turns the OpenID Connect endpoints on. An id <c>surl</c> would refuse (empty, over 128 characters, a duplicate) refuses
    /// the start with its text. May not hold null or an id with <c>:</c> (<see cref="ArgumentException"/>).
    /// </summary>
    public IList<string> OAuth2PublicClients { get; } = [];

    /// <summary>
    /// The redirect URIs each client may use (<c>--oauth2-redirect-uri id=uri</c>, once each, in order; ADR-0211 decision 4).
    /// None by default. A URI <c>surl</c> would refuse (not absolute, a fragment, a wildcard, <c>http</c> beyond loopback, a
    /// seventeenth for one client, a client not given) refuses the start with its text. A null item, a null id or URI, or an id
    /// with <c>=</c> is an <see cref="ArgumentException"/>.
    /// </summary>
    public IList<SurlOAuth2RedirectUri> OAuth2RedirectUris { get; } = [];

    /// <summary>
    /// The users who may sign in at the authorization endpoint and whose claims go into ID tokens (<c>--oauth2-user</c>,
    /// once each, in order; ADR-0211 decision 4). Each names an account in <see cref="Accounts"/> (or one a user file or
    /// mailbox gives), whose password is the user's. None by default. A claim or user <c>surl</c> would refuse (an unknown
    /// claim, a duplicate account, a 65th, an account that does not exist) refuses the start with its text. A null item, a null
    /// or empty account, or a claim name or value holding <c>;</c> (or a name holding <c>=</c>) is an <see cref="ArgumentException"/>.
    /// </summary>
    public IList<SurlOAuth2User> OAuth2Users { get; } = [];

    /// <summary>
    /// The private key that signs ID tokens and JWT access tokens, as PEM text (<c>--oauth2-signing-key</c>, ADR-0211 decisions
    /// 4 and 7): PKCS#8, an RSA key of 2048 bits or more, or an EC P-256 key. <see langword="null"/>, the default, makes an EC
    /// P-256 key at start, so a test needs none. The text is read in memory, never from a file, and is never written to
    /// <see cref="Log"/> or to any exception text. A key <c>surl</c> would refuse refuses the start with a text that holds
    /// none of it. An empty or white-space value is an <see cref="ArgumentException"/>.
    /// </summary>
    public string? OAuth2SigningKey { get; set; }

    /// <summary>
    /// The issuer the discovery document and ID tokens name (<c>--oauth2-issuer</c>), or <see langword="null"/>, the default,
    /// for the origin a request arrived on. An issuer <c>surl</c> would refuse (not an absolute https URL, a trailing slash, an
    /// <c>http</c> one without <see cref="OAuth2AllowPlainHttp"/>) refuses the start with its text.
    /// </summary>
    public string? OAuth2Issuer { get; set; }

    /// <summary>
    /// What an access token is (<c>--oauth2-token-format</c>), or <see langword="null"/>, the default, for opaque strings.
    /// </summary>
    public SurlOAuth2TokenFormat? OAuth2TokenFormat { get; set; }

    /// <summary>
    /// How long a refresh token lives (<c>--oauth2-refresh-lifetime</c>), counted on <see cref="TimeProvider"/>, or
    /// <see langword="null"/>, the default, for one day. A whole number of seconds is needed (a fraction of a second is an
    /// <see cref="ArgumentException"/>); one outside 1 second to 365 days refuses the start with <c>surl</c>'s text.
    /// </summary>
    public TimeSpan? OAuth2RefreshLifetime { get; set; }

    /// <summary>
    /// Lets a client use the <c>plain</c> PKCE method (<c>--oauth2-allow-plain-pkce</c>, warns on start): the challenge is then
    /// the verifier, so anyone who sees an authorization request can redeem the code. Off by default, so only <c>S256</c> is
    /// accepted.
    /// </summary>
    public bool OAuth2AllowPlainPkce { get; set; }

    /// <summary>
    /// Makes every token, code, device code, user code and the made signing key repeat from this number
    /// (<c>--oauth2-seed</c>, warns on start), or <see langword="null"/>, the default, for cryptographic randomness. Every
    /// secret is then guessable, so only a test sets it (ADR-0211 decision 8); it is not <see cref="RandomSeed"/>.
    /// </summary>
    public long? OAuth2Seed { get; set; }

    /// <summary>
    /// The store seeds applied when the instance starts (<c>--seed</c>, once each, in order; ADR-0201), each item as
    /// <c>surl</c> reads the option's value: <c>&lt;store&gt;:&lt;operation&gt;;key=value;...</c>, for example
    /// <c>routes:add_route;method=POST;path=/graphql;status=200;content_type=application/json;body={...}</c>. None by default.
    /// Seeds in <see cref="ConfigFiles"/> and <see cref="AdditionalArguments"/> apply after these. As on <c>surl</c>, a seed
    /// is gone after a reset unless it says <c>keep_on_reset</c>, and a seed <c>surl</c> would refuse refuses the start
    /// with its text. May not hold null.
    /// </summary>
    public IList<string> Seeds { get; } = [];

    /// <summary>
    /// The string keys the Redis keyspace holds before any listener binds, set in order (a later one replaces an
    /// earlier one of the same database and key); none by default, and not a <c>surl</c> option. A reset returns the
    /// keyspace to them (ADR-0158, decisions 3 and 4); a server with a <see cref="DataDirectory"/> or a share on
    /// disk refuses a reset of every store, and resets the keyspace when
    /// <see cref="Protocol.Abstractions.StoreKind.Keyspace"/> is named (ADR-0195). Each publishes a
    /// <see cref="Protocol.Abstractions.StoreChangedEvent"/> with
    /// <see cref="Protocol.Abstractions.StoreChange.Seeded"/>; the fault plan is not consulted. A null item, an
    /// empty key, a database outside 0 to 15 or an expiry outside 1 millisecond to 365 days is an
    /// <see cref="ArgumentException"/>. A key the keyspace refuses, or any key when no <c>redis</c> or <c>rediss</c>
    /// listen URL is served (the extended servers off included), refuses the start with a
    /// <see cref="SurlSeedRefusedException"/>. Assigning <see langword="null"/> leaves it empty.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public IReadOnlyList<SurlRedisKey> RedisKeys
    {
        get;
        set => field = value ?? [];
    } = [];

    /// <summary>
    /// The items the memcached cache holds before any listener binds, set in order (a later one replaces an earlier one
    /// of the same key); none by default, and not a <c>surl</c> option (<c>--seed memcached:set_item</c> is, in
    /// <see cref="Seeds"/>). A reset returns the cache to them, each expiry measured again (ADR-0234 decision 11). Each
    /// publishes a <see cref="Protocol.Abstractions.StoreChangedEvent"/> with
    /// <see cref="Protocol.Abstractions.StoreChange.Seeded"/>; the fault plan is not consulted. A null item, a key that is
    /// not 1 to 250 bytes with no space, carriage return or line feed, a value over 1048576 bytes or an expiry outside
    /// 1 millisecond to 365 days is an <see cref="ArgumentException"/>. An item past the cache's bounds, or any item when
    /// no <c>memcached</c> or <c>memcacheds</c> listen URL is served (the extended servers off included), refuses the
    /// start with a <see cref="SurlStoreOperationRefusedException"/>. Assigning <see langword="null"/> leaves it empty.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public IReadOnlyList<SurlMemcachedSeed> MemcachedItems
    {
        get;
        set => field = value ?? [];
    } = [];

    /// <summary>
    /// The LDIF content records (RFC 2849, at most 16 MiB) the LDAP directory holds before any listener binds, beside
    /// those read from <see cref="DataDirectory"/>; <see langword="null"/>, the default, for none, and not a
    /// <c>surl</c> option. A reset returns the directory to them (ADR-0158, decisions 3 and 4); a server with a
    /// <see cref="DataDirectory"/> or a share on disk refuses a reset of every store, and resets the directory when
    /// <see cref="Protocol.Abstractions.StoreKind.Directory"/> is named (ADR-0195). Each
    /// entry publishes a <see cref="Protocol.Abstractions.StoreChangedEvent"/> with
    /// <see cref="Protocol.Abstractions.StoreChange.Seeded"/>. Text the directory refuses, or any text when no
    /// <c>ldap</c> or <c>ldaps</c> listen URL is served, refuses the start with a
    /// <see cref="SurlSeedRefusedException"/>.
    /// </summary>
    public string? DirectoryLdif { get; set; }

    /// <summary>
    /// The DNS zones held before any listener binds, beside those read from <see cref="DataDirectory"/>; none by
    /// default, and not a <c>surl</c> option. A reset returns to them (ADR-0158, decisions 3 and 4); a server with
    /// a <see cref="DataDirectory"/> or a share on disk refuses a reset of every store, and resets the zones when
    /// <see cref="Protocol.Abstractions.StoreKind.Zones"/> is named (ADR-0195). Each
    /// publishes a <see cref="Protocol.Abstractions.StoreChangedEvent"/> with
    /// <see cref="Protocol.Abstractions.StoreChange.Seeded"/>. A null item, apex or text is an
    /// <see cref="ArgumentException"/>. A zone the zones refuse, or any zone when no <c>dns</c> listen URL is served
    /// (the extended servers off included), refuses the start with a <see cref="SurlSeedRefusedException"/>.
    /// Assigning <see langword="null"/> leaves it empty.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public IReadOnlyList<SurlDnsZone> DnsZones
    {
        get;
        set => field = value ?? [];
    } = [];

    /// <summary>
    /// The server-sent events streams the <c>http</c> or <c>https</c> server holds before any listener binds (ADR-0220,
    /// decision 11), each applied as the <c>sse</c> store's <c>add_stream</c> in process, with no 4,096-character limit
    /// on its text, and kept on a reset; none by default and no word on the command line. A test then adds events with
    /// <see cref="SurlServer.RunStoreOperationAsync"/> (<c>add_event</c>, <c>end_stream</c>). A null item, path or text is an
    /// <see cref="ArgumentException"/>; a stream the store refuses, or any stream when no <c>http</c> or <c>https</c> listen
    /// URL is served, is a <see cref="SurlServerStartException"/> and starts nothing. Assigning <see langword="null"/>
    /// leaves it empty.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public IReadOnlyList<SurlSseStream> EventStreams
    {
        get;
        set => field = value ?? [];
    } = [];

    /// <summary>
    /// Config files read at start (<c>--config</c>, ADR-0101 decision 2), in order, after every property above and before
    /// <see cref="AdditionalArguments"/>, so <see cref="AdditionalArguments"/> can override a file and a file the properties.
    /// A refusal inside a file is <c>surl</c>'s, prefixed by <c>&lt;file&gt;:&lt;line&gt;: </c>. <c>-</c> (standard input) is refused.
    /// None by default.
    /// </summary>
    public IList<string> ConfigFiles { get; } = [];

    /// <summary>
    /// Any other <c>surl</c> option, as <c>surl</c>'s own words, read after the properties above and after <see cref="ConfigFiles"/>.
    /// <c>--help</c>, <c>--aihelp</c>, <c>--manual</c>, <c>--version</c>, <c>--log-file</c>,
    /// <c>--trace</c> and <c>--trace-ascii</c> belong to a host and are refused.
    /// </summary>
    public IList<string> AdditionalArguments { get; } = [];

    /// <summary>
    /// Where the start-up warnings, the status lines and the exchange log are written, at
    /// <see cref="LogLevel"/>, byte for byte as <c>surl</c> writes them; <see langword="null"/>, the
    /// default, writes nothing.
    /// </summary>
    public TextWriter? Log { get; set; }

    /// <summary>
    /// The level <see cref="Log"/> is written at (<c>--log-level</c>, ADR-0033);
    /// <see cref="Output.LogLevel.Info"/> by default.
    /// </summary>
    public LogLevel LogLevel { get; set; } = LogLevel.Info;

    /// <summary>The one clock every exchange runs on; <see cref="TimeProvider.System"/> by default.</summary>
    /// <exception cref="ArgumentNullException">Set to <see langword="null"/>.</exception>
    public TimeProvider TimeProvider
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = TimeProvider.System;

    /// <summary>
    /// Whether the extended protocol servers are served by this server (ADR-0083, decision 6), or
    /// <see langword="null"/>, the default, to read the process's <c>SURL_EXTENSIONS</c> at start.
    /// </summary>
    public bool? AreExtensionsTurnedOn { get; set; }

    /// <summary>
    /// Whether the server records what each client sent and was sent, for
    /// <see cref="SurlServer.Exchanges"/> (ADR-0099, decision 7); off by default, and nothing is
    /// recorded or kept when off. It is not a <c>surl</c> option and adds no word.
    /// </summary>
    public bool RecordExchanges { get; set; }

    /// <summary>
    /// The most exchanges <see cref="SurlServer.Exchanges"/> keeps, 1000 by default; past it the
    /// oldest is dropped and <see cref="SurlServer.DroppedExchangeCount"/> grows. Must be positive.
    /// </summary>
    public int MaxRecordedExchanges { get; set; } = 1000;

    /// <summary>
    /// The most bytes kept of one exchange, both directions together, 1 MiB by default; past it no
    /// more of that exchange's bytes are kept and its <see cref="SurlExchangeRecord.IsTruncated"/> is
    /// true. Must be positive.
    /// </summary>
    public int MaxRecordedBytesPerExchange { get; set; } = 1_048_576;

    /// <summary>
    /// The most events <see cref="SurlServer.FindEvents"/> and <see cref="SurlServer.WaitForEventAsync"/> keep,
    /// without their bytes, 10000 by default (ADR-0124 decision 1); past it the oldest is dropped and
    /// <see cref="SurlServer.DroppedEventCount"/> grows. Kept only while <see cref="RecordExchanges"/> is on.
    /// Must be positive.
    /// </summary>
    public int MaxRecordedEvents { get; set; } = 10000;

    /// <summary>The shortest <see cref="HookTimeLimit"/>: 1 millisecond.</summary>
    public static readonly TimeSpan MinHookTimeLimit = TimeSpan.FromMilliseconds(1);

    /// <summary>The longest <see cref="HookTimeLimit"/>: 30 seconds.</summary>
    public static readonly TimeSpan MaxHookTimeLimit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a response override (<see cref="SurlServerFaults.AddOverride"/>) may take to decide, on
    /// <see cref="TimeProvider"/> (ADR-0124, decision 5): 1 second by default, from <see cref="MinHookTimeLimit"/> to
    /// <see cref="MaxHookTimeLimit"/>. Past it the point is served as if the override were not there and a
    /// <see cref="HookFailedEvent"/> with <see cref="HookFailure.TimedOut"/> is published. It is not a <c>surl</c>
    /// option and adds no word.
    /// </summary>
    public TimeSpan HookTimeLimit { get; set; } = TimeSpan.FromSeconds(1);
}
