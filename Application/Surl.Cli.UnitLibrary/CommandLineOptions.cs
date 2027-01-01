using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Security.Authentication;
using Surl.Cookies;
using Surl.Output;
using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// ADR-0007 section 2's Phase 1 option table, with ADR-0010 section 3's <c>--cert-type</c>,
/// <c>--key-type</c> and <c>--pass</c>, ADR-0033 section 2's logging options and ADR-0032 section 1's
/// authentication options, looked up by long and by short name. Each row carries
/// its help (ADR-0034 decision 2), so an option cannot be added without it.
/// </summary>
internal static class CommandLineOptions
{
    // ADR-0034 decision 5's paragraphs, each checked against the code it describes.
    private const string AllowAnonymousExplanation =
        "Accepts requests and logins without checking credentials. For example, HTTP serves a request as "
        + "anonymous and sends no challenge, MQTT answers every well-formed CONNECT with CONNACK 0 whatever credentials it "
        + "carries, SMTP takes mail and IMAP and POP3 open mailboxes with no login, FTP logs every USER and PASS in, and SSH logs every client in, with any credential or none; "
        + "the other servers whose help pages list this option let a client in without an account too. "
        + "Some checks and refusals stay. --auth still decides which SASL mechanisms and APOP are served. With --keytab, "
        + "a Kerberos ticket must still check against its keys. SASL external still needs a TLS client certificate, and "
        + "an LDAP DIGEST-MD5 or NTLM bind, GSS-SPNEGO's NTLM included, still needs the account's password. S3 and "
        + "Cloud Storage check a signature that is sent and accept only a signed write. Azure Storage checks a signature "
        + "or bearer token that is sent, refuses a bearer token over plain HTTP without --allow-plaintext-auth, and "
        + "accepts a write only with one of the two. An OCI registry issues only pull tokens, so nothing can be pushed. "
        + "MCP refuses its OAuth password logins and an Authorization other than Bearer, gRPC one other than Basic or "
        + "Bearer, WebTransport NTLM and Negotiate, and NATS an NKey or JWT login. TLS client certificates, TLS-SRP and "
        + "coaps pre-shared keys are checked as before, and xmpp with a certificate still requires STARTTLS without "
        + "--allow-plaintext-auth. "
        + "A test uses it to fetch or publish without setting up accounts. It is not the default because anyone "
        + "who can reach a listener can then, with no login, read what surl serves, send and read mail, and publish "
        + "and subscribe, held back only by what --share-access and --topic-access grant; uploading files still needs "
        + "--allow-uploads. surl warns on every start while it is on, from the info log level up.";

    private const string AllowPlaintextAuthExplanation =
        "Accepts passwords and tokens sent over an unencrypted connection, which surl refuses unchecked by default. "
        + "For example, HTTP Basic and Bearer over http:// "
        + "and an MQTT password over mqtt:// are checked instead of refused unchecked (403 Forbidden, CONNACK 5), "
        + "Basic and Bearer are offered in a 401 over http://, SMTP offers PLAIN and LOGIN over smtp:// and IMAP accepts LOGIN and offers PLAIN and LOGIN over imap:// without STARTTLS, "
        + "POP3 offers USER, PLAIN and LOGIN over pop3:// without STLS, "
        + "and an FTP password over ftp:// without AUTH TLS is checked instead of refused (530); "
        + "the other servers whose help pages list this option likewise take a password or token sent in clear. "
        + "It also leaves STARTTLS optional on xmpp, whose listen URL then needs no certificate, and --user-ldap's "
        + ";plaintext is refused without it. A test uses it to log in without a certificate. "
        + "It is not the default because anyone who can watch the network reads the password as it is sent. "
        + "surl warns on every start while it is on, from the info log level up.";

    private const string AuthExplanation =
        "Sets the authentication methods surl accepts and offers, a comma-separated list in any case. For HTTP: "
        + "negotiate, ntlm, digest, basic, bearer and aws-sigv4. The HTTP, RTSP, WebSocket, DNS over HTTPS and "
        + "SignalR servers judge logins by these, and so does WebTransport, which serves neither ntlm nor negotiate; "
        + "gRPC takes only basic and bearer of them, and MCP and Cloud Storage only bearer. It does not decide MCP's "
        + "OAuth password logins, the tokens MCP issues itself or a Cloud Storage signature. For SASL logins to the SMTP, IMAP, POP3, LDAP, "
        + "AMQP 0-9-1, AMQP 1.0, Kafka, XMPP and MQTT 5.0 servers, each mechanism by its name in lower case, as curl's "
        + "login option AUTH=<mech> names it: gssapi, scram-sha-256, scram-sha-512, scram-sha-1, ntlm, digest-md5, "
        + "cram-md5, plain, login, oauthbearer, xoauth2 and external, and apop for POP3's APOP. The MQTT 5.0 server "
        + "(mqtt5, mqtt5s and mqtt5+ws) runs only scram-sha-256 and scram-sha-1, as a CONNECT's Authentication "
        + "Method, and only when --auth names them. Kafka runs only plain, scram-sha-256 and scram-sha-512, and XMPP "
        + "only scram-sha-256, scram-sha-1 and plain. LDAP also offers GSS-SPNEGO when negotiate is accepted. "
        + "It does not decide a password sent outside HTTP and SASL: IMAP's LOGIN, POP3's USER and PASS, an LDAP "
        + "simple bind or an MQTT 5.0 CONNECT's password. For SMB: ntlmv1, "
        + "the only login curl makes in an SMB session setup; accepting ntlm never accepts it. "
        + "external logs in as the TLS client certificate --cacert verifies, so it is "
        + "offered only on a connection that sent one. gssapi logs in with a Kerberos ticket checked against the "
        + "--keytab keys, as the account named for the ticket's client principal, such as user@EXAMPLE.COM, and is offered "
        + "first; a start that gives it without --keytab is refused (exit code 2). surl refuses a word outside the "
        + "list as an option badly used (exit code 2). A test uses it to offer one method alone, such as --auth "
        + "digest for curl's --digest. ntlm and negotiate are not in the default because an NTLM response is built "
        + "on MD4 and HMAC-MD5 of the password and is open to relay and offline cracking, and Negotiate carries "
        + "NTLM; ntlmv1 is not because its responses are DES over the bare MD4 hash of the password, open to "
        + "offline cracking by anyone who sees one; gssapi is not because it needs --keytab; digest-md5 is not because RFC 6331 made it Historic and curl picks it over every other mechanism; "
        + "apop is not because its MD5 construction leaks password characters to anyone who can choose the "
        + "timestamp it signs. surl warns on every start while --auth is given, from the info log level up, "
        + "naming the methods it accepts.";

    // ADR-0014 Amendment 1: the one explanation of an option that loosens nothing, so --help says how curl ends.
    private const string MqttHoldSubscriptionExplanation =
        "Without it an mqtt or mqtts subscribe gets SUBACK, the retained messages and DISCONNECT. With it surl "
        + "holds each subscription open, sends it every later publish, from any protocol, and sends DISCONNECT right "
        + "after the PUBLISH that reaches the count on the connection, retained messages counted, so curl exits 0. "
        + "A count of 0 is never reached. Until the count is reached, curl's own --max-time ends the fetch with exit "
        + "28 and what had arrived on stdout, and a connection surl closes, on stop or at one of its limits, exits "
        + "56. Give curl -N to read each message as it arrives.";

    private const string SelfSignedExplanation =
        "Serves a throwaway self-signed certificate, made at start, for a listen URL of a scheme that starts "
        + "with TLS (such as https) when no --cert is given; without it, without --cert and without TLS-SRP "
        + "(--tlsauthtype SRP or --tlsuser), such a URL is refused at start. TLS-SRP secures TCP only, so a "
        + "webtransport or DNS over QUIC URL, or a coaps one with no account, needs --cert or --self-signed "
        + "even then. A test uses it to serve a secure scheme without a certificate file; curl then needs "
        + "-k. It is not the default because no client can verify the certificate, so a client cannot tell surl "
        + "from anyone else on the path. It cannot be used with --cert. surl warns when it makes the certificate, "
        + "from the info log level up.";

    private const string ThrowawayEchKeyExplanation =
        "Asks for a throwaway Encrypted Client Hello (ECH) key for this public name, made at start, written nowhere "
        + "and gone with the server, so a test needs no RFC 9934 key file. It is not the default because no client "
        + "can know the key beforehand. It cannot be used with --ech-key, TLS-SRP or --tls-max below 1.3. TLS "
        + "and QUIC listeners serve ECH with it; coaps listeners do not. surl writes the ECHConfigList "
        + "a client is given to the start log, from the info log level up.";

    private const string ThrowawayHostKeyExplanation =
        "Makes a throwaway RSA 3072-bit SSH host key at start for an scp or sftp listen URL when no --hostkey is "
        + "given; without it, and without --hostkey, such a URL is refused at start. A test uses it to serve "
        + "SSH without a key file; curl then needs the key's SHA-256 hash pinned, or -k. It is not the default "
        + "because no client can know the key beforehand, so a client cannot tell surl from anyone else on the path. "
        + "It cannot be used with --hostkey. surl warns when it makes the key, from the info log level up, naming "
        + "the hash to pin.";

    private const string HaproxyProtocolExplanation =
        "Every connection must start with a PROXY protocol header, which curl --haproxy-protocol and a load "
        + "balancer send, and surl believes the client address the peer claims in it, so anything that can reach "
        + "a listener can claim any address. A connection without the header is closed; QUIC and datagram listeners "
        + "read none. A start that gives it warns. It is not the default because only a listener that nothing but your "
        + "proxy reaches can believe that address.";

    private const string S3PlaintextExplanation =
        "Serves every s3 listen URL as plain HTTP/1.1 instead of TLS from the first byte, so it needs no --cert "
        + "or --self-signed. A test uses it for an S3 client pointed at an http:// custom endpoint "
        + "(AWS_ENDPOINT_URL=http://...). Requests are still signed and checked with AWS Signature Version 4, which "
        + "sends no secret, so --allow-plaintext-auth is not needed with it. It is not the default because every "
        + "S3 endpoint is HTTPS, and anyone who can watch the network reads every object as it is sent. "
        + "surl warns on every start while it is on, from the info log level up.";

    private const string OciPlaintextExplanation =
        "Serves every oci listen URL as plain HTTP/1.1 instead of TLS from the first byte, so it needs no --cert "
        + "or --self-signed, and its token realm is http://<authority>/token. A test uses it for a registry client "
        + "pointed at an http:// registry (an insecure registry). Passwords and tokens still need "
        + "--allow-plaintext-auth over it. It is not the default because every registry endpoint is HTTPS, and "
        + "anyone who can watch the network reads every image as it is sent. "
        + "surl warns on every start while it is on, from the info log level up.";

    private const string AzPlaintextExplanation =
        "Serves every az listen URL as plain HTTP/1.1 instead of TLS from the first byte, so it needs no --cert "
        + "or --self-signed. A test uses it for an Azure Blob client pointed at an emulator-style http:// endpoint. "
        + "A bearer token still needs --allow-plaintext-auth over it. It is not the default because every Azure "
        + "Blob endpoint is HTTPS, and anyone who can watch the network reads every blob as it is sent. "
        + "surl warns on every start while it is on, from the info log level up.";

    private const string GsPlaintextExplanation =
        "Serves every gs listen URL as plain HTTP/1.1 instead of TLS from the first byte, so it needs no --cert "
        + "or --self-signed. A test uses it for a Google Cloud Storage client pointed at an emulator-style http:// "
        + "endpoint. A bearer token still needs --allow-plaintext-auth over it. It is not the default because every "
        + "Google Cloud Storage endpoint is HTTPS, and anyone who can watch the network reads every object as it is "
        + "sent. surl warns on every start while it is on, from the info log level up.";

    private const string FaultExplanation =
        "Adds a fault rule that makes surl misbehave on purpose: delay (ms=<0-600000>, at accept or stage=command), "
        + "drop the connection (at accept, stage=command, or after-bytes=<n> sent, ended with close=reset (the default) or close=graceful, which needs after-bytes above 0; with stage=command, after-bytes=<n> cuts an http or https response after n body bytes), refuse-login, error (a reply=<code text> "
        + "that fits the scheme's error shape, with scheme= or listener=; an HTTP error may add body=<text>, the answer's text/plain body) or out-of-space. Keys listener, scheme, account, "
        + "path and command scope it, and times=<1-1000000> limits how often it applies; repeat it for more rules, at most 256. "
        + "A test uses it to check how its client copes with a slow, failing or full server. It is not the default because "
        + "a server that misbehaves on purpose looks broken to every other client.";

    private const string WebDavExplanation =
        "Lets the http and https servers answer WebDAV (RFC 4918): OPTIONS, GET, HEAD and PROPFIND, and under --allow-uploads "
        + "also PUT, MKCOL, DELETE, COPY, MOVE, PROPPATCH, LOCK and UNLOCK. PROPFIND takes Depth 0 or 1 on the served folder and "
        + "is answered 207 Multi-Status. A test uses it to list and change a folder a client treats as a WebDAV collection. It "
        + "is not the default because a PROPFIND of Depth 1 lists a folder's members whatever --list-directories says, so a "
        + "start without --list-directories writes a warning.";

    private const string OAuth2SeedExplanation =
        "Makes every OAuth 2.0 token, code and device code, and the signing key made at start, come from the seed, so a test that "
        + "starts twice with the same seed gets the same claims and the same JWKS. It is not --random-seed, which never seeds a secret. "
        + "A seeded provider's tokens can be guessed by anyone who knows the seed, so a start writes a warning.";

    private const string WireGuardAcceptAnyPeerExplanation =
        "Lets any client key open a tunnel to the WireGuard peer and leaves the inner addresses a client may use unchecked, so a test "
        + "needs no --wireguard-peer for each client it starts. It is not the default because anyone who can reach the UDP port and "
        + "knows the peer's public key can then open a tunnel and reach every server served inside it. "
        + "surl warns on every start while it is on, from the info log level up.";

    private const string WireGuardSeedExplanation =
        "Makes the WireGuard peer's generated private key, ephemeral keys, sender indexes and cookie secrets come from the seed, so a "
        + "test that starts twice with the same seed gets the same public key line. It is not --random-seed, which never seeds a secret. "
        + "A seeded key can be guessed by anyone who knows the seed, so a start writes a warning.";
    private const string OdohSeedExplanation =
        "Makes the Oblivious DoH target's key (unless --odoh-key gives it) and every response nonce come from the seed, so a test that "
        + "starts twice with the same seed fetches the same configuration. It is not --random-seed, which never seeds a secret. "
        + "A seeded key can be guessed by anyone who knows the seed, so a start writes a warning.";

    private const string PrivacyPassSeedExplanation =
        "Makes the Privacy Pass issuer's key (unless --privacy-pass-key gives it) and the nonces of tokens a test mints come from the seed, "
        + "so a test that starts twice with the same seed gets the same key, key ID and directory. It is not --random-seed, which never "
        + "seeds a secret. A seeded key can be guessed by anyone who knows the seed, so a start writes a warning.";

    private const string DpopSeedExplanation =
        "Makes the DPoP nonces the server issues come from the seed, so a test that starts twice with the same seed is sent the same nonces. "
        + "It is not --random-seed, which never seeds a secret. A nonce only limits replay and is not a credential, but a seeded one can be "
        + "guessed by anyone who knows the seed, so a start writes a warning.";

    private const string OhttpSeedExplanation =
        "Makes the Oblivious HTTP gateway's key (unless --ohttp-key gives it) and every response nonce come from the seed, so a test that "
        + "starts twice with the same seed fetches the same key configuration. It is not --random-seed, which never seeds a secret. "
        + "A seeded key can be guessed by anyone who knows the seed, so a start writes a warning.";

    private const string OhttpRelayInsecureExplanation =
        "Lets an Oblivious HTTP relay accept any certificate from an https gateway, which is how it reaches a surl gateway served with "
        + "--self-signed. It is not the default because a relay that trusts any certificate can be made to send sealed requests to an "
        + "impostor, so a start writes a warning.";
    private const string OdohProxyInsecureExplanation =
        "Lets the Oblivious DoH proxy accept any certificate from its target, which is how it reaches a surl target served with "
        + "--self-signed. It is not the default because a proxy that trusts any certificate can be made to send sealed queries to an "
        + "impostor. surl warns on every start while it is on, from the info log level up.";

    private const string ControlExplanation =
        "Asks for the test control endpoint on an http listen URL on loopback (localhost, 127.0.0.0/8 or ::1; port 0 "
        + "allowed), through which a test suite not written in .NET will query events, set faults and seed, reset, "
        + "snapshot and restore stores over HTTP and JSON; surl serves it. It needs --control-token-file <file>, whose first line is the bearer token "
        + "every request must send; surl never generates or prints one. A test uses it to drive surl from outside .NET. "
        + "It is not the default because whoever holds the token can change this server's files, mail, messages, "
        + "accounts and faults.";

    private const string ControlTokenFileExplanation =
        "Names the file whose first line, without its line end, is the bearer token every request to the --control "
        + "endpoint must send; it is refused without --control, and --control is refused without it. A test writes its own "
        + "token there so only it can drive surl. It is not the default because surl never generates a token: printing "
        + "one would print a secret.";

#pragma warning disable SYSLIB0039 // --tlsv1.0 and --tlsv1.1 name the old versions on purpose (ADR-0007 section 2).
    private static readonly CommandLineOption[] Table =
    [
        new("help", 'h', CommandLineOptionKind.Help, Negatable: false, SetFlag: null, ApplyArgument: null, OptionArgumentType.OptionalSubject,
            new("<subject>", "Get help for commands", ["surl"], IsInShortList: true, Default: null)),
        new("aihelp", null, CommandLineOptionKind.AiHelp, Negatable: false, SetFlag: null, ApplyArgument: null, OptionArgumentType.OptionalTopic,
            new("<topic>", "Markdown help for AI agents", ["surl"], IsInShortList: true, Default: null)),
        new("version", 'V', CommandLineOptionKind.Version, Negatable: false, SetFlag: null, ApplyArgument: null, OptionArgumentType.None,
            new(null, "Show version number and quit", ["surl"], IsInShortList: true, Default: null)),
        new("manual", 'M', CommandLineOptionKind.Manual, Negatable: false, SetFlag: null, ApplyArgument: null, OptionArgumentType.None,
            new(null, "Display the full manual", ["surl"], IsInShortList: false, Default: null)),
        WithArgument<string>("config", 'K', OptionArgumentReader.Path, (c, v) => c with { ConfigFiles = [.. c.ConfigFiles, v] },
            new("<file>", "Read options from a file (repeatable)", ["surl"], IsInShortList: false, Default: "none read")),
        WithArgument<string>("url", null, OptionArgumentReader.ListenUrlText, (c, _) => c,
            new("<listen URL>", "Add a listen URL (repeatable)", ["surl"], IsInShortList: false, Default: "none")),
        WithArgument<string>("proxy", 'x', OptionArgumentReader.ProxyListenUrlText, (c, _) => c,
            new("<listen URL>", "Add a proxy listener (repeatable)", ["proxy"], IsInShortList: false, Default: "none")),
        WithArgument<CommandLineAccount>("proxy-user", 'U', OptionArgumentReader.Account, (c, v) => c with { ProxyAccounts = [.. c.ProxyAccounts, v] },
            new("<user:password>", "Add a proxy account (repeatable)", ["auth", "masque", "proxy", "socks"], IsInShortList: false, Default: "no login asked"))
            with { ArgumentHoldsSecret = true },
        WithArgument<string>("proxy-user-file", null, OptionArgumentReader.Path, (c, v) => c with { ProxyUserFile = v },
            new("<file>", "Read proxy accounts from a file", ["auth", "masque", "proxy", "socks"], IsInShortList: false, Default: "none")),
        WithArgument<ProxyAllowedOrigin>("proxy-allow-origin", null, OptionArgumentReader.AllowedOrigin, (c, v) => c with { ProxyAllowedOrigins = [.. c.ProxyAllowedOrigins, v] },
            new("<address>", "Let the proxy reach more origins", ["masque", "proxy", "security", "socks"], IsInShortList: false, Default: "loopback only")),
        WithArgument<IReadOnlyList<string>>("proxy-auth", null, OptionArgumentReader.AuthenticationMethods, (c, v) => c with { GivenProxyAuthenticationMethods = v },
            new("<methods>", "Methods the proxy accepts", ["auth", "proxy"], IsInShortList: false, Default: "digest,basic")),
        WithArgument<string>("unix-socket", null, OptionArgumentReader.Path,
            (c, v) => c with { UnixSocket = new UnixSocketAddress(v, isAbstract: false) },
            new("<path>", "Listen on a Unix domain socket file", ["surl"], IsInShortList: false, Default: "TCP")),
        WithArgument<string>("abstract-unix-socket", null, OptionArgumentReader.AbstractSocketName,
            (c, v) => c with { UnixSocket = new UnixSocketAddress(v, isAbstract: true) },
            new("<name>", "Listen on an abstract socket (Linux)", ["surl"], IsInShortList: false, Default: "TCP")),
        WithArgument<NamedPipeAddress>("named-pipe", null, OptionArgumentReader.NamedPipeName,
            (c, v) => c with { NamedPipe = v },
            new("<name>", "Listen on a Windows named pipe", ["surl"], IsInShortList: false, Default: "TCP")),
        WithArgument<VmSocketAddress>("vm-socket", null, OptionArgumentReader.VmSocketEndpoint,
            (c, v) => c with { VmSocket = v },
            new("<endpoint>", "Listen on a Hyper-V socket or vsock", ["security", "surl"], IsInShortList: false, Default: "TCP")),
        Flag("verbose", 'v', negatable: true, (c, on) => c with { LogLevel = on ? LogLevel.Verbose : LogLevel.Info },
            new(null, "Log every exchange event", ["logging"], IsInShortList: true, Default: "off")),
        Flag("silent", 's', negatable: true, (c, on) => c with { LogLevel = on ? LogLevel.None : LogLevel.Info },
            new(null, "Silent mode", ["logging"], IsInShortList: true, Default: "off")),
        Flag("show-error", 'S', negatable: true, (c, on) => c with { ShowError = on },
            new(null, "Show error even when -s is used", ["logging"], IsInShortList: false, Default: "off")),
        WithArgument<LogLevel>("log-level", null, OptionArgumentReader.LogLevelWord, (c, v) => c with { LogLevel = v },
            new("<level>", "Set the log level", ["logging"], IsInShortList: false, Default: "info")),
        WithArgument<string>("trace", null, OptionArgumentReader.Path,
            (c, v) => c with { LogLevel = LogLevel.Trace, TraceFile = v, TraceLayout = TraceDumpLayout.HexAndAscii },
            new("<file>", "Write a debug trace to <file>", ["logging"], IsInShortList: false, Default: "none")),
        WithArgument<string>("trace-ascii", null, OptionArgumentReader.Path,
            (c, v) => c with { LogLevel = LogLevel.Trace, TraceFile = v, TraceLayout = TraceDumpLayout.Ascii },
            new("<file>", "Like --trace, but without hex", ["logging"], IsInShortList: false, Default: "none")),
        Flag("trace-time", null, negatable: true, (c, on) => c with { TraceTime = on },
            new(null, "Add time stamps to log lines", ["logging"], IsInShortList: false, Default: "off")),
        WithArgument<string>("write-out", 'w', OptionArgumentReader.Text, (c, v) => c with { WriteOut = v },
            new("<format>", "Print <format> after each exchange", ["logging"], IsInShortList: false, Default: "none")),
        WithArgument<string>("log-file", null, OptionArgumentReader.Path, (c, v) => c with { LogFile = v },
            new("<file>", "Append the log to <file>", ["logging"], IsInShortList: false, Default: "stderr")),
        WithArgument<string>("directory", null, OptionArgumentReader.Path, (c, v) => c with { DataDirectory = v },
            new("<directory>", "Data directory, else in memory", ["azure-storage", "content", "dict", "ftp", "gopher", "gs", "http", "imap", "ldap", "mqtt", "oci", "pop3", "rtsp", "s3", "smb", "smtp", "ssh", "tftp", "websocket"], IsInShortList: true, Default: "in memory")),
        Flag("allow-uploads", null, negatable: true, (c, on) => c with { AllowUploads = on },
            new(null, "Accept uploads into served files", ["azure-storage", "content", "ftp", "gs", "oci", "rtsp", "s3", "security", "smb", "ssh", "tftp"], IsInShortList: true, Default: "off")),
        Flag("list-directories", null, negatable: true, (c, on) => c with { ListDirectories = on },
            new(null, "Answer directory listings", ["azure-storage", "content", "ftp", "gopher", "gs", "http", "s3", "security", "ssh", "websocket"], IsInShortList: true, Default: "off")),
        Flag("follow-symlinks", null, negatable: true, (c, on) => c with { FollowSymlinks = on },
            new(null, "Follow links that stay in the root", ["content", "dict", "ftp", "gopher", "http", "security", "smb", "ssh", "tftp"], IsInShortList: false, Default: "off")),
        Flag("allow-peer-links", null, negatable: true, (c, on) => c with { AllowPeerLinks = on },
            new(null, "Let a peer make links", ["security", "ssh"], IsInShortList: false, Default: "off")),
        Flag("serve-dot-files", null, negatable: true, (c, on) => c with { ServeDotFiles = on },
            new(null, "Serve names that start with a dot", ["content", "dict", "ftp", "gopher", "http", "security", "smb", "ssh", "tftp"], IsInShortList: false, Default: "off")),
        Flag("allow-zone-transfer", null, negatable: true, (c, on) => c with { AllowZoneTransfer = on },
            new(null, "Answer DNS zone transfers (AXFR, IXFR)", ["dns", "security"], IsInShortList: false, Default: "off")),
        WithArgument<int>("mqtt-hold-subscription", null, OptionArgumentReader.Number, (c, v) => c with { MqttHoldSubscriptionCount = v },
            new("<count>", "Hold a subscribe open for live publishes", ["mqtt"], IsInShortList: false, Default: "off",
                MqttHoldSubscriptionExplanation)),
        Flag("mqtt5-disconnect-after-retained", null, negatable: true, (c, on) => c with { Mqtt5DisconnectAfterRetained = on },
            new(null, "End a subscribe after retained messages", ["mqtt5"], IsInShortList: false, Default: "off")),
        WithArgument<IReadOnlyList<string>>("dns-transport", null, OptionArgumentReader.DnsTransports, (c, v) => c with { DnsTransports = v },
            new("<list>", "DNS transports to serve", ["dns", "tls"], IsInShortList: false, Default: "udp,tcp")),
        WithArgument<IReadOnlyList<string>>("syslog-transport", null, OptionArgumentReader.SyslogTransports, (c, v) => c with { SyslogTransports = v },
            new("<list>", "Transports of syslog URLs", ["messages", "syslog"], IsInShortList: false, Default: "udp,tcp")),
        WithArgument<string>("kafka-fetch-compression", null, OptionArgumentReader.KafkaFetchCompression, (c, v) => c with { KafkaFetchCompression = v },
            new("<codec>", "Codec of fetched Kafka record batches", ["kafka"], IsInShortList: false, Default: "none")),
        WithArgument<int>("max-connections", null, OptionArgumentReader.Number, (c, v) => c with { MaxConnections = v },
            new("<number>", "Connections at once, all listeners", ["limits"], IsInShortList: false, Default: "1024")),
        WithArgument<int>("max-connections-per-address", null, OptionArgumentReader.Number, (c, v) => c with { MaxConnectionsPerAddress = v },
            new("<number>", "Connections at once per address", ["limits"], IsInShortList: false, Default: "100")),
        WithArgument<TimeSpan>("idle-timeout", null, OptionArgumentReader.Seconds, (c, v) => c with { IdleTimeout = v },
            new("<seconds>", "Close an exchange idle this long", ["amqp", "amqp1", "limits", "nats", "stomp", "syslog"], IsInShortList: false, Default: "120")),
        WithArgument<TimeSpan>("max-time", 'm', OptionArgumentReader.Seconds, (c, v) => c with { MaxTime = v },
            new("<seconds>", "Longest time one exchange may take", ["limits"], IsInShortList: false, Default: "3600")),
        WithArgument<TimeSpan>("shutdown-grace", null, OptionArgumentReader.Seconds,
            (c, v) => c with { ShutdownGracePeriod = v == Timeout.InfiniteTimeSpan ? TimeSpan.Zero : v },
            new("<seconds>", "Time a stop waits for exchanges", ["limits"], IsInShortList: false, Default: "5")),
        WithArgument<TimeSpan>("head-timeout", null, OptionArgumentReader.Seconds, (c, v) => c with { Limits = c.Limits with { HeadTimeout = v } },
            new("<seconds>", "Time to send a request head", ["amqp1", "dict", "ftp", "gopher", "http", "imap", "ldap", "limits", "mqtt", "nats", "oci", "pop3", "rtsp", "s3", "smb", "smtp", "socks", "ssh", "stomp", "websocket"], IsInShortList: false, Default: "30")),
        WithArgument<long>("max-request-head", null, OptionArgumentReader.Bytes, (c, v) => c with { Limits = c.Limits with { MaxRequestHeadBytes = v } },
            new("<bytes>", "Largest HTTP or RTSP request head", ["http", "limits", "oci", "rtsp", "s3", "websocket"], IsInShortList: false, Default: "100k")),
        WithArgument<long>("max-line", null, OptionArgumentReader.Bytes, (c, v) => c with { Limits = c.Limits with { MaxLineBytes = v } },
            new("<bytes>", "Longest command line accepted", ["dict", "ftp", "gopher", "imap", "limits", "nats", "pop3", "smtp", "stomp", "telnet"], IsInShortList: false, Default: "8192")),
        WithArgument<long>("max-message", null, OptionArgumentReader.Bytes, (c, v) => c with { Limits = c.Limits with { MaxMessageBytes = v } },
            new("<bytes>", "Largest framed message accepted", ["amqp1", "ldap", "limits", "mqtt", "nats", "smb", "ssh", "stomp", "websocket"], IsInShortList: false, Default: "1M")),
        WithArgument<long>("max-filesize", null, OptionArgumentReader.Bytes, (c, v) => c with { Limits = c.Limits with { MaxUploadBytes = v } },
            new("<bytes>", "Largest upload accepted", ["amqp1", "ftp", "http", "imap", "limits", "mqtt", "nats", "oci", "rtsp", "s3", "smb", "smtp", "ssh", "stomp", "tftp"], IsInShortList: false, Default: "100M")),
        Flag("tlsv1.0", null, negatable: false, (c, _) => c with { LowestTlsVersion = SslProtocols.Tls },
            new(null, "Accept TLS 1.0 or later", ["security", "tls"], IsInShortList: false, Default: null)),
        Flag("tlsv1.1", null, negatable: false, (c, _) => c with { LowestTlsVersion = SslProtocols.Tls11 },
            new(null, "Accept TLS 1.1 or later", ["security", "tls"], IsInShortList: false, Default: null)),
        Flag("tlsv1.2", null, negatable: false, (c, _) => c with { LowestTlsVersion = SslProtocols.Tls12 },
            new(null, "Accept TLS 1.2 or later (default)", ["tls"], IsInShortList: false, Default: null)),
        Flag("tlsv1.3", null, negatable: false, (c, _) => c with { LowestTlsVersion = SslProtocols.Tls13 },
            new(null, "Accept TLS 1.3 or later", ["tls"], IsInShortList: false, Default: null)),
        WithArgument<SslProtocols>("tls-max", null, OptionArgumentReader.TlsVersion, (c, v) => c with { HighestTlsVersion = v },
            new("<version>", "Highest TLS version accepted", ["tls"], IsInShortList: false, Default: "1.3")),
        WithArgument<string>("cert", null, OptionArgumentReader.Path, (c, v) => c with { CertificateFile = v },
            new("<file>", "Server certificate file", ["ldap", "smb", "tls"], IsInShortList: true, Default: "none")),
        WithArgument<CertificateFileFormat>("cert-type", null, OptionArgumentReader.CertificateType, (c, v) => c with { CertificateType = v },
            new("<type>", "Format of --cert: PEM, DER or P12", ["tls"], IsInShortList: false, Default: "PEM")),
        WithArgument<string>("key", null, OptionArgumentReader.Path, (c, v) => c with { KeyFile = v },
            new("<file>", "Private key for --cert", ["ldap", "smb", "tls"], IsInShortList: true, Default: "the key in the --cert file")),
        WithArgument<CertificateFileFormat>("key-type", null, OptionArgumentReader.KeyType, (c, v) => c with { KeyType = v },
            new("<type>", "Format of --key: PEM or DER", ["tls"], IsInShortList: false, Default: "PEM")),
        WithArgument<string>("pass", null, OptionArgumentReader.Text, (c, v) => c with { KeyPassphrase = v },
            new("<phrase>", "Passphrase for --key and --hostkey", ["ssh", "tls"], IsInShortList: false, Default: "none")),
        WithArgument<string>("cacert", null, OptionArgumentReader.Path, (c, v) => c with { CaCertificateFile = v },
            new("<file>", "CA certificates for client certs", ["ldap", "syslog", "tls"], IsInShortList: false, Default: "none")),
        WithArgument<TlsAuthenticationType>("tlsauthtype", null, OptionArgumentReader.TlsAuthenticationTypeWord, (c, v) => c with { TlsAuthenticationType = v },
            new("<type>", "Serve TLS-SRP: SRP is the only type", ["tls"], IsInShortList: false, Default: "certificates")),
        WithArgument<string>("tlsuser", null, OptionArgumentReader.SrpUserName, (c, v) => c with { TlsUser = v },
            new("<name>", "TLS-SRP user name (needs --tlspassword)", ["auth", "tls"], IsInShortList: false, Default: "none")),
        WithArgument<string>("tlspassword", null, OptionArgumentReader.Text, (c, v) => c with { TlsPassword = v },
            new("<password>", "TLS-SRP password (needs --tlsuser)", ["auth", "tls"], IsInShortList: false, Default: "none"))
            with { ArgumentHoldsSecret = true },
        WithArgument<string>("srp-verifiers", null, OptionArgumentReader.Path, (c, v) => c with { SrpVerifierFile = v },
            new("<file>", "TLS-SRP accounts, GnuTLS tpasswd file", ["auth", "tls"], IsInShortList: false, Default: "none")),
        WithArgument<string>("srp-groups", null, OptionArgumentReader.Path, (c, v) => c with { SrpGroupFile = v },
            new("<file>", "TLS-SRP groups, GnuTLS tpasswd.conf", ["auth", "tls"], IsInShortList: false, Default: "none")),
        WithArgument<string>("ech-key", null, OptionArgumentReader.Path, (c, v) => c with { EchKeyFiles = [.. c.EchKeyFiles, v] },
            new("<file>", "ECH key file, RFC 9934 (repeatable)", ["tls"], IsInShortList: false, Default: "none")),
        WithArgument<string>("throwaway-ech-key", null, OptionArgumentReader.EchPublicName, (c, v) => c with { ThrowawayEchKeyPublicName = v },
            new("<public-name>", "Throwaway ECH key for a name", ["security", "testing", "tls"], IsInShortList: false, Default: "none",
                ThrowawayEchKeyExplanation)),
        WithArgument<CommandLineAccount>("user", 'u', OptionArgumentReader.Account, (c, v) => c with { Accounts = [.. c.Accounts, v] },
            new("<user:password>", "Add an account (repeatable)", ["amqp", "amqp1", "auth", "azure-storage", "coap", "dns", "ftp", "grpc", "gs", "http", "imap", "kafka", "ldap", "mcp", "memcached", "mqtt", "mqtt5", "nats", "oci", "pop3", "redis", "rtsp", "s3", "signalr", "smb", "smtp", "socketio", "ssh", "stomp", "websocket", "webtransport", "xmpp"], IsInShortList: true, Default: "no accounts"))
            with { ArgumentHoldsSecret = true },
        WithArgument<string>("user-file", null, OptionArgumentReader.Path, (c, v) => c with { UserFile = v },
            new("<file>", "Read accounts from a file", ["amqp", "amqp1", "auth", "azure-storage", "coap", "dns", "ftp", "grpc", "gs", "http", "imap", "kafka", "ldap", "mcp", "memcached", "mqtt", "mqtt5", "nats", "oci", "pop3", "redis", "rtsp", "s3", "signalr", "smb", "smtp", "socketio", "ssh", "stomp", "websocket", "webtransport", "xmpp"], IsInShortList: true, Default: "none")),
        WithArgument<ConfiguredLdapAccountSource>("user-ldap", null, ConfiguredLdapAccountSourceReader.Reading, (c, v) => c with { UserLdap = v },
            new("<ldap-url>[;...]", "Check logins against LDAP", ["auth"], IsInShortList: false, Default: "none: the accounts alone"))
            with { ArgumentHoldsSecret = true },
        WithArgument<ConfiguredGroup>("group", null, ConfiguredGroupReader.Reading, (c, v) => c with { Groups = [.. c.Groups, v] },
            new("<name>=<member>,...", "Name a group of accounts (repeatable)", ["auth"], IsInShortList: false, Default: "no groups")),
        WithArgument<string>("mail-domain", null, MailDomainNames.Reading, (c, v) => c with { MailDomains = [.. c.MailDomains, v] },
            new("<domain>", "Serve mail for a domain (repeatable)", ["mail"], IsInShortList: false, Default: "none: the domain is ignored")),
        WithArgument<ConfiguredMailbox>("mailbox", null, ConfiguredMailboxReader.Reading, (c, v) => c with { Mailboxes = [.. c.Mailboxes, v] },
            new("<address>:<password>[;...]", "Add a mailbox and login (repeatable)", ["auth", "mail"], IsInShortList: false, Default: "no mailboxes"))
            with { ArgumentHoldsSecret = true },
        WithArgument<ConfiguredMailAlias>("mail-alias", null, ConfiguredMailAliasReader.Reading, (c, v) => c with { MailAliases = [.. c.MailAliases, v] },
            new("<alias>=<to>,...", "Forward an address (repeatable)", ["mail"], IsInShortList: false, Default: "none")),
        WithArgument<ConfiguredMailCatchAll>("mail-catch-all", null, ConfiguredMailCatchAllReader.Reading, (c, v) => c with { MailCatchAlls = [.. c.MailCatchAlls, v] },
            new("<domain>=<to>", "Catch unknown addresses (repeatable)", ["mail"], IsInShortList: false, Default: "none: mail to an unknown address is discarded")),
        Flag("mail-delivered-to", null, negatable: true, (c, on) => c with { DeliveredTo = on },
            new(null, "Write Delivered-To lines into stored mail", ["mail"], IsInShortList: false, Default: "off")),
        WithArgument<ConfiguredSharedFolder>("shared-folder", null, ConfiguredSharedFolderReader.Reading, (c, v) => c with { SharedFolders = [.. c.SharedFolders, v] },
            new("<name>=<who>,...", "Share an IMAP folder (repeatable)", ["mail"], IsInShortList: false, Default: "none")),
        WithArgument<string>("mailbox-file", null, OptionArgumentReader.Path, (c, v) => c with { MailboxFiles = [.. c.MailboxFiles, v] },
            new("<file>", "Read mailboxes from CSV (repeatable)", ["auth", "mail"], IsInShortList: false, Default: "none")),
        WithArgument<ConfiguredShare>("share", null, ConfiguredShareReader.Reading, (c, v) => c with { Shares = [.. c.Shares, v] },
            new("<name>=<path>[;...]", "Serve a folder as a share (repeatable)", ["content"], IsInShortList: false, Default: "none: one served root")),
        WithArgument<ConfiguredShareAccess>("share-access", null, ConfiguredShareAccessReader.Reading, (c, v) => c with { ShareAccess = [.. c.ShareAccess, v] },
            new("<share>=<member>:<r/rw>,...", "Share grants (repeatable)", ["content"], IsInShortList: false, Default: "none: a share is open")),
        WithArgument<ConfiguredBucket>("bucket", null, ConfiguredBucketReader.Reading, (c, v) => c with { Buckets = [.. c.Buckets, v] },
            new("<name>=<path>", "Map a bucket to a path (repeatable)", ["content", "s3"], IsInShortList: false, Default: "none")),
        WithArgument<ConfiguredTopic>("topic", null, ConfiguredTopicReader.Reading, (c, v) => c with { Topics = [.. c.Topics, v] },
            new("<filter>[;...]", "Declare a message topic (repeatable)", ["messages"], IsInShortList: false, Default: "none")),
        WithArgument<ConfiguredQueue>("queue", null, ConfiguredQueueReader.Reading, (c, v) => c with { Queues = [.. c.Queues, v] },
            new("<name>[;durable]", "Create a named message queue (repeatable)", ["messages"], IsInShortList: false, Default: "none")),
        WithArgument<ConfiguredTopicMap>("topic-map", null, ConfiguredTopicMapReader.Reading, (c, v) => c with { TopicMaps = [.. c.TopicMaps, v] },
            new("<scheme>:<name>=<scheme>:<name>", "Alias a topic (repeatable)", ["messages"], IsInShortList: false, Default: "none: the default name mapping")),
        WithArgument<ConfiguredTopicAccess>("topic-access", null, ConfiguredTopicAccessReader.Reading, (c, v) => c with { TopicAccess = [.. c.TopicAccess, v] },
            new("<filter>=<member>:<right>,...", "Topic grants (repeatable)", ["messages"], IsInShortList: false, Default: "none: every caller may publish and subscribe")),
        WithArgument<string>("keytab", null, OptionArgumentReader.Path, (c, v) => c with { KeytabFile = v },
            new("<file>", "Read Kerberos service keys from a keytab file", ["auth", "ldap", "socks"], IsInShortList: false, Default: "none")),
        Flag("allow-anonymous", null, negatable: true, (c, on) => c with { AllowAnonymous = on },
            new(null, "Accept most logins or none (warns)", ["amqp", "amqp1", "auth", "azure-storage", "coap", "dns", "ftp", "grpc", "gs", "http", "imap", "kafka", "ldap", "mcp", "memcached", "mqtt", "mqtt5", "nats", "oci", "pop3", "proxy", "redis", "rtsp", "s3", "security", "signalr", "smb", "smtp", "socketio", "socks", "ssh", "stomp", "syslog", "testing", "websocket", "webtransport", "xmpp"], IsInShortList: false, Default: "off",
                AllowAnonymousExplanation)),
        Flag("allow-plaintext-auth", null, negatable: true, (c, on) => c with { AllowPlaintextAuthentication = on },
            new(null, "Accept passwords in clear (warns)", ["amqp", "amqp1", "auth", "azure-storage", "ftp", "grpc", "gs", "http", "imap", "kafka", "ldap", "mcp", "memcached", "mqtt", "mqtt5", "nats", "oci", "pop3", "proxy", "redis", "rtsp", "security", "signalr", "smtp", "socketio", "socks", "stomp", "testing", "websocket", "xmpp"], IsInShortList: false, Default: "off",
                AllowPlaintextAuthExplanation)),
        WithArgument<IReadOnlyList<string>>("auth", null, OptionArgumentReader.AuthenticationMethods, (c, v) => c with { GivenAuthenticationMethods = v },
            new("<methods>", "Authentication methods accepted", ["amqp", "amqp1", "auth", "dns", "grpc", "gs", "http", "imap", "kafka", "ldap", "mcp", "mqtt5", "pop3", "rtsp", "security", "signalr", "smb", "smtp", "testing", "websocket", "webtransport", "xmpp"], IsInShortList: false, Default: "digest,cram-md5,basic,plain,login,bearer,oauthbearer,xoauth2,external,aws-sigv4",
                AuthExplanation)),
        Flag("self-signed", null, negatable: true, (c, on) => c with { SelfSigned = on },
            new(null, "Throwaway certificate (warns)", ["ldap", "security", "smb", "testing", "tls"], IsInShortList: false, Default: "off",
                SelfSignedExplanation)),
        Flag("s3-plaintext", null, negatable: true, (c, on) => c with { S3Plaintext = on },
            new(null, "Serve s3 as plain HTTP (warns)", ["s3", "security", "testing"], IsInShortList: false, Default: "off",
                S3PlaintextExplanation)),
        Flag("oci-plaintext", null, negatable: true, (c, on) => c with { OciPlaintext = on },
            new(null, "Serve oci as plain HTTP (warns)", ["oci", "security", "testing"], IsInShortList: false, Default: "off",
                OciPlaintextExplanation)),
        Flag("az-plaintext", null, negatable: true, (c, on) => c with { AzPlaintext = on },
            new(null, "Serve az as plain HTTP (warns)", ["azure-storage", "security", "testing"], IsInShortList: false, Default: "off",
                AzPlaintextExplanation)),
        Flag("gs-plaintext", null, negatable: true, (c, on) => c with { GsPlaintext = on },
            new(null, "Serve gs as plain HTTP (warns)", ["gs", "security", "testing"], IsInShortList: false, Default: "off",
                GsPlaintextExplanation)),
        WithArgument<string>("hostkey", null, OptionArgumentReader.Path, (c, v) => c with { HostKeyFiles = [.. c.HostKeyFiles, v] },
            new("<file>", "SSH host private key file", ["auth", "ssh"], IsInShortList: false, Default: "none")),
        WithArgument<string>("hostcert", null, OptionArgumentReader.Path, (c, v) => c with { HostCertificateFiles = [.. c.HostCertificateFiles, v] },
            new("<file>", "SSH host certificate file", ["auth", "ssh"], IsInShortList: false, Default: "none")),
        Flag("throwaway-hostkey", null, negatable: true, (c, on) => c with { ThrowawayHostKey = on },
            new(null, "Throwaway SSH host key (warns)", ["security", "ssh", "testing"], IsInShortList: false, Default: "off",
                ThrowawayHostKeyExplanation)),
        Flag("haproxy-protocol", null, negatable: true, (c, on) => c with { HaproxyProtocol = on },
            new(null, "Trust PROXY protocol headers (warns)", ["security", "testing"], IsInShortList: false, Default: "off",
                HaproxyProtocolExplanation)),
        WithArgument<ConfiguredFault>("fault", null,ConfiguredFaultReader.Reading, (c, v) => c with { Faults = [.. c.Faults, v] },
            new("<kind>[;<key>=<value>]", "Misbehave on purpose (repeatable)", ["security", "testing"], IsInShortList: false, Default: "no faults",
                FaultExplanation)),
        WithArgument<ConfiguredSeed>("seed", null, ConfiguredSeedReader.Reading, (c, v) => c with { Seeds = [.. c.Seeds, v] },
            new("<store>:<op>[;...]", "Seed a store before serving (repeatable)", ["testing"], IsInShortList: false, Default: "no seeds")),
        WithArgument<CookieDefinition>("set-cookie", null, ConfiguredCookieReader.Reading, (c, v) => c with { Cookies = [.. c.Cookies, v] },
            new("<cookie>", "Set a cookie on HTTP replies (repeatable)", ["http"], IsInShortList: false, Default: "no cookies set")),
        WithArgument<ConfiguredResponseHeader>("add-header", null, ConfiguredResponseHeaderReader.Reading, (c, v) => c with { ResponseHeaders = [.. c.ResponseHeaders, v] },
            new("<field>", "Add a response field (repeatable)", ["http"], IsInShortList: false, Default: "no fields added")),
        WithArgument<ConfiguredClientHintHeader>("accept-ch", null, ClientHintOptionReader.HeaderReading, (c, v) => c with { AcceptClientHints = [.. c.AcceptClientHints, v] },
            new("<hints>", "Advertise client hints (repeatable)", ["http"], IsInShortList: false, Default: "no hints advertised")),
        WithArgument<ConfiguredClientHintHeader>("critical-ch", null, ClientHintOptionReader.HeaderReading, (c, v) => c with { CriticalClientHints = [.. c.CriticalClientHints, v] },
            new("<hints>", "Mark hints critical (repeatable)", ["http"], IsInShortList: false, Default: "no hints advertised")),
        WithArgument<ConfiguredClientHintVariant>("vary", null, ClientHintOptionReader.VariantReading, (c, v) => c with { ClientHintVariants = [.. c.ClientHintVariants, v] },
            new("<variant>", "Serve a file by a field (repeatable)", ["http"], IsInShortList: false, Default: "no file chosen by a field")),
        WithArgument<ConfiguredEventStream>("sse", null, ConfiguredEventStreamReader.Reading, (c, v) => c with { EventStreams = [.. c.EventStreams, v] },
            new("<path>=<file>", "Serve a file as events (repeatable)", ["http", "testing"], IsInShortList: false, Default: "no streams")),
        WithArgument<ConfiguredCompressionDictionary>("compression-dictionary", null, ConfiguredCompressionDictionaryReader.Reading, (c, v) => c with { CompressionDictionaries = [.. c.CompressionDictionaries, v] },
            new("<path>", "Serve a dictionary (repeatable)", ["compression", "http", "testing"], IsInShortList: false, Default: "no dictionaries")),
        WithArgument<OAuth2ClientCredential>("oauth2-client", null, OAuth2OptionReader.Client, (c, v) => c with { OAuth2Clients = [.. c.OAuth2Clients, v] },
            new("<id:secret>", "Add an OAuth 2.0 client (repeatable)", ["auth", "http"], IsInShortList: false, Default: "no provider"))
            with { ArgumentHoldsSecret = true },
        WithArgument<string>("oauth2-token-path", null, OAuth2OptionReader.TokenPath, (c, v) => c with { OAuth2TokenPath = v },
            new("<path>", "Path of the OAuth 2.0 token endpoint", ["auth", "http"], IsInShortList: false, Default: "/oauth2/token")),
        WithArgument<int>("oauth2-token-lifetime", null, OAuth2OptionReader.TokenLifetime, (c, v) => c with { OAuth2TokenLifetimeSeconds = v },
            new("<n>", "Seconds an OAuth 2.0 token lives", ["auth", "http"], IsInShortList: false, Default: "3600")),
        Flag("oauth2-allow-http", null, negatable: true, (c, on) => c with { OAuth2AllowHttp = on },
            new(null, "Serve OAuth 2.0 on plain http (warns)", ["auth", "security"], IsInShortList: false, Default: "off")),
        WithArgument<string>("oauth2-public-client", null, OAuth2OpenIdOptionReader.PublicClient, (c, v) => c with { OAuth2PublicClients = [.. c.OAuth2PublicClients, v] },
            new("<id>", "Add a secretless OAuth 2.0 client", ["auth", "http"], IsInShortList: false, Default: "none")),
        WithArgument<OAuth2RedirectUri>("oauth2-redirect-uri", null, OAuth2OpenIdOptionReader.RedirectUri, (c, v) => c with { OAuth2RedirectUris = [.. c.OAuth2RedirectUris, v] },
            new("<id=uri>", "Register a client redirect URI", ["auth", "http"], IsInShortList: false, Default: "none")),
        WithArgument<OAuth2UserDefinition>("oauth2-user", null, OAuth2OpenIdOptionReader.User, (c, v) => c with { OAuth2Users = [.. c.OAuth2Users, v] },
            new("<account;claim=v>", "Make an account an OpenID user", ["auth", "http"], IsInShortList: false, Default: "none")),
        WithArgument<string>("oauth2-signing-key", null, OptionArgumentReader.Path, (c, v) => c with { OAuth2SigningKeyFile = v },
            new("<file>", "PEM key that signs OpenID tokens", ["auth", "http"], IsInShortList: false, Default: "a key made at start")),
        WithArgument<string>("oauth2-issuer", null, OAuth2OpenIdOptionReader.Issuer, (c, v) => c with { OAuth2Issuer = v },
            new("<url>", "Issuer of OpenID Connect tokens", ["auth", "http"], IsInShortList: false, Default: "the listener's origin")),
        WithArgument<OAuth2TokenFormat>("oauth2-token-format", null, OAuth2OpenIdOptionReader.TokenFormat, (c, v) => c with { OAuth2TokenFormat = v },
            new("<word>", "Make access tokens opaque or jwt", ["auth", "http"], IsInShortList: false, Default: "opaque")),
        WithArgument<int>("oauth2-refresh-lifetime", null, OAuth2OpenIdOptionReader.RefreshLifetime, (c, v) => c with { OAuth2RefreshLifetimeSeconds = v },
            new("<n>", "Seconds a refresh token lives", ["auth", "http"], IsInShortList: false, Default: "86400")),
        Flag("oauth2-allow-plain-pkce", null, negatable: true, (c, on) => c with { OAuth2AllowPlainPkce = on },
            new(null, "Accept the plain PKCE method (warns)", ["auth", "security"], IsInShortList: false, Default: "off")),
        WithArgument<long>("oauth2-seed", null, OAuth2OpenIdOptionReader.Seed, (c, v) => c with { OAuth2Seed = v },
            new("<n>", "Repeatable OAuth 2.0 tokens (warns)", ["auth", "security", "testing"], IsInShortList: false, Default: "random",
                OAuth2SeedExplanation)),
        WithArgument<string>("wireguard-private-key", null, OptionArgumentReader.Path, (c, v) => c with { WireGuardPrivateKeyFile = v },
            new("<file>", "WireGuard peer's private key file", ["testing", "wireguard"], IsInShortList: false, Default: "a key made at start"))
            with { ArgumentHoldsSecret = true },
        WithArgument<ConfiguredWireGuardPeer>("wireguard-peer", null, WireGuardOptionReader.Peer, (c, v) => c with { WireGuardPeers = [.. c.WireGuardPeers, v] },
            new("<key>[,<address>]", "Allow a WireGuard client (repeatable)", ["testing", "wireguard"], IsInShortList: false, Default: "none")),
        WithArgument<ConfiguredWireGuardPresharedKey>("wireguard-preshared-key", null, WireGuardOptionReader.PresharedKey, (c, v) => c with { WireGuardPresharedKeys = [.. c.WireGuardPresharedKeys, v] },
            new("<key>=<file>", "Preshared key file (repeatable)", ["testing", "wireguard"], IsInShortList: false, Default: "32 zero bytes"))
            with { ArgumentHoldsSecret = true },
        WithArgument<System.Net.IPAddress>("wireguard-address", null, WireGuardOptionReader.Address, (c, v) => c with { WireGuardAddress = v },
            new("<address>", "WireGuard peer's own tunnel address", ["testing", "wireguard"], IsInShortList: false, Default: "10.77.0.1")),
        WithArgument<int>("wireguard-mtu", null, WireGuardOptionReader.Mtu, (c, v) => c with { WireGuardMtu = v },
            new("<n>", "WireGuard tunnel MTU", ["testing", "wireguard"], IsInShortList: false, Default: "1420")),
        Flag("wireguard-accept-any-peer", null, negatable: true, (c, on) => c with { WireGuardAcceptAnyPeer = on },
            new(null, "Accept any WireGuard client (warns)", ["security", "testing", "wireguard"], IsInShortList: false, Default: "off",
                WireGuardAcceptAnyPeerExplanation)),
        WithArgument<System.Net.IPAddress>("masque-address", null, MasqueOptionReader.Address, (c, v) => c with { MasqueAddress = v },
            new("<address>", "MASQUE proxy's own tunnel address", ["masque", "security"], IsInShortList: false, Default: "10.78.0.1")),
        WithArgument<System.Net.IPAddress>("masque-client-address", null, MasqueOptionReader.Address, (c, v) => c with { MasqueClientAddress = v },
            new("<address>", "Address a MASQUE client is assigned", ["masque", "security"], IsInShortList: false, Default: "10.78.0.2")),
        WithArgument<long>("wireguard-seed", null, OptionArgumentReader.Seed, (c, v) => c with { WireGuardSeed = v },
            new("<n>", "Repeatable WireGuard keys (warns)", ["security", "testing", "wireguard"], IsInShortList: false, Default: "random",
                WireGuardSeedExplanation)),
        Flag("odoh-target", null, negatable: true, (c, on) => c with { OdohTarget = on },
            new(null, "Answer Oblivious DoH as a target", ["dns", "testing"], IsInShortList: false, Default: "off")),
        Flag("odoh-proxy", null, negatable: true, (c, on) => c with { OdohProxy = on },
            new(null, "Forward Oblivious DoH as a proxy", ["dns", "testing"], IsInShortList: false, Default: "off")),
        WithArgument<string>("odoh-key", null, OptionArgumentReader.Path, (c, v) => c with { OdohKeyFile = v },
            new("<file>", "Oblivious DoH target's key file", ["dns", "testing"], IsInShortList: false, Default: "a key made at start"))
            with { ArgumentHoldsSecret = true },
        WithArgument<long>("odoh-seed", null, OptionArgumentReader.Seed, (c, v) => c with { OdohSeed = v },
            new("<n>", "Repeatable Oblivious DoH key (warns)", ["dns", "security", "testing"], IsInShortList: false, Default: "random",
                OdohSeedExplanation)),
        Flag("odoh-proxy-insecure", null, negatable: true, (c, on) => c with { OdohProxyInsecure = on },
            new(null, "Trust any Oblivious DoH cert (warns)", ["dns", "security", "testing"], IsInShortList: false, Default: "off",
                OdohProxyInsecureExplanation)),
        WithArgument<string>("ohttp-gateway", null, ObliviousHttpOptionReader.GatewayPath, (c, v) => c with { OhttpGatewayPath = v },
            new("<path>", "Serve Oblivious HTTP at a path", ["http", "testing"], IsInShortList: false, Default: "no gateway")),
        WithArgument<ObliviousRelayDefinition>(ObliviousHttpOptionReader.RelayLongName, null, ObliviousHttpOptionReader.Relay, (c, v) => c with { OhttpRelays = [.. c.OhttpRelays, v] },
            new("<path>=<URL>", "Relay Oblivious HTTP (repeatable)", ["http", "testing"], IsInShortList: false, Default: "no relay")),
        WithArgument<string>("ohttp-key", null, OptionArgumentReader.Path, (c, v) => c with { OhttpKeyFile = v },
            new("<file>", "Oblivious HTTP gateway's key file", ["http", "testing"], IsInShortList: false, Default: "a key made at start"))
            with { ArgumentHoldsSecret = true },
        WithArgument<long>("ohttp-seed", null, OptionArgumentReader.Seed, (c, v) => c with { OhttpSeed = v },
            new("<n>", "Repeatable OHTTP gateway key (warns)", ["http", "security", "testing"], IsInShortList: false, Default: "random",
                OhttpSeedExplanation)),
        Flag("ohttp-relay-insecure", null, negatable: true, (c, on) => c with { OhttpRelayInsecure = on },
            new(null, "Trust any OHTTP gateway cert (warns)", ["http", "security", "testing"], IsInShortList: false, Default: "off",
                OhttpRelayInsecureExplanation)),
        Flag("otlp-receiver", null, negatable: true, (c, on) => c with { OtlpReceiver = on },
            new(null, "Receive OTLP/HTTP telemetry", ["http", "testing"], IsInShortList: false, Default: "off")),
        WithArgument<string>("otlp-path-prefix", null, OtlpReceiverOptionReader.PathPrefix, (c, v) => c with { OtlpPathPrefix = v },
            new("<path>", "Path before OTLP /v1/ paths", ["http", "testing"], IsInShortList: false, Default: "none")),
        Flag("resumable-uploads", null, negatable: true, (c, on) => c with { ResumableUploads = on },
            new(null, "Accept tus and draft resumable uploads", ["http", "testing"], IsInShortList: false, Default: "off")),
        WithArgument<int>("resumable-upload-lifetime", null, ResumableUploadsOptionReader.Lifetime, (c, v) => c with { ResumableUploadLifetimeSeconds = v },
            new("<n>", "Seconds an idle resumable upload lasts", ["http", "testing"], IsInShortList: false, Default: "3600")),
        Flag("dpop-required", null, negatable: true, (c, on) => c with { DpopRequired = on },
            new(null, "Take tokens only with a DPoP proof", ["auth", "http"], IsInShortList: false, Default: "off")),
        WithArgument<string>(DpopOptionReader.BindLongName, null, DpopOptionReader.Thumbprint, (c, v) => c with { DpopBind = c.DpopBind.Contains(v) ? c.DpopBind : [.. c.DpopBind, v] },
            new("<jkt>", "Bind DPoP tokens to a key (repeatable)", ["auth", "http"], IsInShortList: false, Default: "any key")),
        Flag("dpop-nonce", null, negatable: true, (c, on) => c with { DpopNonce = on },
            new(null, "Demand a DPoP server nonce", ["auth", "http"], IsInShortList: false, Default: "off")),
        WithArgument<int>("dpop-nonce-lifetime", null, DpopOptionReader.NonceLifetime, (c, v) => c with { DpopNonceLifetimeSeconds = v },
            new("<n>", "Seconds a DPoP nonce is current", ["auth", "http"], IsInShortList: false, Default: "300")),
        WithArgument<int>("dpop-iat-window", null, DpopOptionReader.IatWindow, (c, v) => c with { DpopIatWindowSeconds = v },
            new("<n>", "Seconds a proof's iat may be off", ["auth", "http"], IsInShortList: false, Default: "300")),
        WithArgument<string>("dpop-alg", null, DpopOptionReader.Algorithm, (c, v) => c with { DpopAlgorithms = c.DpopAlgorithms.Contains(v) ? c.DpopAlgorithms : [.. c.DpopAlgorithms, v] },
            new("<name>", "Allowed DPoP signature (repeatable)", ["auth", "http"], IsInShortList: false, Default: "ES256, PS256 and RS256")),
        WithArgument<long>("dpop-seed", null, OptionArgumentReader.Seed, (c, v) => c with { DpopSeed = v },
            new("<n>", "Repeatable DPoP nonces (warns)", ["auth", "http", "security", "testing"], IsInShortList: false, Default: "unpredictable",
                DpopSeedExplanation)),
        Flag("privacy-pass-issuer", null, negatable: true, (c, on) => c with { PrivacyPassIssuer = on },
            new(null, "Host a Privacy Pass issuer", ["auth", "http"], IsInShortList: false, Default: "off")),
        WithArgument<string>("privacy-pass-issuer-path", null, PrivacyPassOptionReader.Path, (c, v) => c with { PrivacyPassIssuerPath = v },
            new("<path>", "Path the issuer takes token requests at", ["auth", "http"], IsInShortList: false, Default: "/privacy-pass/token-request")),
        WithArgument<string>("privacy-pass-issuer-name", null, PrivacyPassOptionReader.IssuerName, (c, v) => c with { PrivacyPassIssuerName = v },
            new("<name>", "The issuer name in each challenge", ["auth", "http"], IsInShortList: false, Default: "the request's own host")),
        WithArgument<string>("privacy-pass-key", null, OptionArgumentReader.Path, (c, v) => c with { PrivacyPassKeyFile = v },
            new("<file>", "Privacy Pass issuer's private key (PEM)", ["auth", "http"], IsInShortList: false, Default: "a key made at start"))
            with { ArgumentHoldsSecret = true },
        WithArgument<string>("privacy-pass-token-key", null, OptionArgumentReader.Path, (c, v) => c with { PrivacyPassTokenKeyFile = v },
            new("<file>", "Token key an origin trusts", ["auth", "http"], IsInShortList: false, Default: "the issuer's own key")),
        WithArgument<long>("privacy-pass-seed", null, OptionArgumentReader.Seed, (c, v) => c with { PrivacyPassSeed = v },
            new("<n>", "Repeatable Privacy Pass key (warns)", ["auth", "http", "security", "testing"], IsInShortList: false, Default: "random",
                PrivacyPassSeedExplanation)),
        WithArgument<int>("privacy-pass-type", null, PrivacyPassOptionReader.TokenType, (c, v) => c with { PrivacyPassTypes = [.. c.PrivacyPassTypes.Where(type => type != v), v] },
            new("<type>", "Privacy Pass token type (repeatable)", ["auth", "http"], IsInShortList: false, Default: "2")),
        WithArgument<string>("privacy-pass-voprf-key", null, OptionArgumentReader.Path, (c, v) => c with { PrivacyPassVoprfKeyFile = v },
            new("<file>", "Type 1 issuer's secret key (hex)", ["auth", "http"], IsInShortList: false, Default: "a key made at start"))
            with { ArgumentHoldsSecret = true },
        WithArgument<string>(PrivacyPassOptionReader.RequireLongName, null, PrivacyPassOptionReader.Path, (c, v) => c with { RequirePrivateTokenPaths = [.. c.RequirePrivateTokenPaths, v] },
            new("<path>", "Need a Privacy Pass token (repeatable)", ["auth", "http"], IsInShortList: false, Default: "no path needs one")),
        Flag("webdav", null, negatable: false, (c, _) => c with { WebDav = true },
            new(null, "Answer WebDAV requests (warns)", ["http", "security", "testing"], IsInShortList: false, Default: "off",
                WebDavExplanation)),
        WithArgument<string>("control", null, OptionArgumentReader.ControlListenUrlText, (c, _) => c,
            new("<listen URL>", "Serve the test control endpoint", ["security", "testing"], IsInShortList: false, Default: "off",
                ControlExplanation)),
        WithArgument<string>("control-token-file", null, OptionArgumentReader.Path, (c, v) => c with { ControlTokenFile = v },
            new("<file>", "Bearer token file for --control", ["security", "testing"], IsInShortList: false, Default: "none",
                ControlTokenFileExplanation)),
        WithArgument<long>("random-seed", null, OptionArgumentReader.Seed, (c, v) => c with { RandomSeed = v },
            new("<n>", "Seed non-secret identifiers", ["testing"], IsInShortList: false, Default: "unseeded")),
        WithArgument<CommandLineAuthorizedKeys>("authorized-keys", null, OptionArgumentReader.AuthorizedKeys,
            (c, v) => c with { AuthorizedKeys = [.. c.AuthorizedKeys, v] },
            new("<user:file>", "SSH public keys a user may use", ["auth", "ssh"], IsInShortList: false, Default: "none")),
        Flag("allow-weak-ssh-algorithms", null, negatable: true, (c, on) => c with { AllowWeakSshAlgorithms = on },
            new(null, "Offer weak SSH algorithms (warns)", ["security", "ssh"], IsInShortList: false, Default: "off")),
        Flag("allow-tcp-forwarding", null, negatable: true, (c, on) => c with { AllowTcpForwarding = on },
            new(null, "Allow SSH TCP forwarding (warns)", ["security", "ssh"], IsInShortList: false, Default: "off")),
        WithArgument<string>("tcp-forwarding-destination", null, TcpForwardingOptionReader.Destination,
            (c, v) => c with { TcpForwardingDestinations = [.. c.TcpForwardingDestinations, v] },
            new("<dest>", "Widen SSH forwarding destinations", ["security", "ssh"], IsInShortList: false, Default: "loopback only")),
        WithArgument<IReadOnlyList<string>>("ssh-ciphers", null, OptionArgumentReader.SshAlgorithmNames, (c, v) => c with { SshCiphers = v },
            new("<names>", "Offer only these SSH ciphers", ["ssh"], IsInShortList: false, Default: "every cipher offered")),
        WithArgument<IReadOnlyList<string>>("ssh-macs", null, OptionArgumentReader.SshAlgorithmNames, (c, v) => c with { SshMacs = v },
            new("<names>", "Offer only these SSH MACs", ["ssh"], IsInShortList: false, Default: "every MAC offered")),
        Flag("ws-echo", null, negatable: true, (c, on) => c with { WsEcho = on },
            new(null, "Echo client messages, not the path", ["websocket"], IsInShortList: false, Default: "off")),
        WithArgument<string>("ws-subprotocol", null, WebSocketSubprotocolOptionReader.Name,
            (c, v) => c with { WsSubprotocols = c.WsSubprotocols.Contains(v) ? c.WsSubprotocols : [.. c.WsSubprotocols, v] },
            new("<name>", "Speak a WebSocket subprotocol (repeatable)", ["websocket"], IsInShortList: false, Default: "none")),
        Flag("ws-subprotocol-required", null, negatable: true, (c, on) => c with { WsSubprotocolRequired = on },
            new(null, "Refuse offers naming none served", ["websocket"], IsInShortList: false, Default: "off")),
        WithArgument<string>("ws-extended-connect", null, WebSocketExtendedConnectOptionReader.Version,
            (c, v) => c with { WsExtendedConnect = c.WsExtendedConnect.Contains(v) ? c.WsExtendedConnect : [.. c.WsExtendedConnect, v] },
            new("<version>", "WebSocket over h2 or h3 (repeatable)", ["websocket", "http"], IsInShortList: false, Default: "none")),
        Flag("http3", null, negatable: true, (c, on) => c with { Http3 = on },
            new(null, "Also serve HTTP/3 over QUIC on https", ["http"], IsInShortList: false, Default: "off")),
    ];
#pragma warning restore SYSLIB0039

    private static readonly FrozenDictionary<string, CommandLineOption> ByLongName =
        Table.ToFrozenDictionary(option => option.LongName, StringComparer.Ordinal);

    private static readonly FrozenDictionary<char, CommandLineOption> ByShortName =
        Table.Where(option => option.ShortName is not null).ToFrozenDictionary(option => option.ShortName!.Value);

    /// <summary>Every option in the table, in table order.</summary>
    public static IReadOnlyList<CommandLineOption> All => Table;

    /// <summary>Finds an option by its long name, spelled in full, without <c>--</c>.</summary>
    /// <param name="longName">The long name (<c>max-time</c>).</param>
    /// <param name="option">The option, when found.</param>
    /// <returns><see langword="true"/> when the table has the option.</returns>
    public static bool TryFindLong(string longName, [NotNullWhen(true)] out CommandLineOption? option) =>
        ByLongName.TryGetValue(longName, out option);

    /// <summary>Finds an option by its short name, without <c>-</c>.</summary>
    /// <param name="shortName">The short name (<c>m</c>).</param>
    /// <param name="option">The option, when found.</param>
    /// <returns><see langword="true"/> when the table has the option.</returns>
    public static bool TryFindShort(char shortName, [NotNullWhen(true)] out CommandLineOption? option) =>
        ByShortName.TryGetValue(shortName, out option);

    private static CommandLineOption Flag(string longName, char? shortName, bool negatable, SetFlag setFlag, OptionHelp help) =>
        new(
            longName,
            shortName,
            CommandLineOptionKind.Flag,
            negatable,
            setFlag,
            ApplyArgument: null,
            negatable ? OptionArgumentType.NegatableFlag(longName) : OptionArgumentType.NotNegatableFlag,
            help);

    private static CommandLineOption WithArgument<T>(
        string longName,
        char? shortName,
        OptionArgumentReading<T> reading,
        Func<SurlCommandLine, T, SurlCommandLine> set,
        OptionHelp help)
    {
        string? Apply(string argument, ref SurlCommandLine commandLine)
        {
            var failure = reading.Read(argument, out var value);
            if (failure is null)
            {
                commandLine = set(commandLine, value);
            }

            return failure;
        }

        return new(longName, shortName, CommandLineOptionKind.Argument, Negatable: false, SetFlag: null, Apply, reading.Type, help);
    }
}
