namespace Surl.Cli.Help;

[TestClass]
public sealed class HelpTextTests
{
    private static readonly string NewLine = Environment.NewLine;

    [TestMethod]
    public void HelpCategories_EachNamesAtLeastOneOption_SoNoCategoryPageIsOnlyItsHeading()
    {
        foreach (var category in HelpCategories.All)
        {
            Assert.IsTrue(CommandLineOptions.All.Any(option => option.Help.Categories.Contains(category.Name)), category.Name);
        }
    }

    private static readonly string[] CategoryListLines =
    [
        " amqp           AMQP 0-9-1 and AMQPS protocol (extended)",
        " amqp1          AMQP 1.0 protocol (extended)",
        " auth           Accounts and authentication methods",
        " azure-storage  Azure Blob and Data Lake Storage protocol (extended)",
        " coap           CoAP and CoAPS protocol (extended)",
        " compression    Compression of served answers",
        " content        Served files and the data directory",
        " dict           DICT protocol",
        " dns            DNS protocol (extended)",
        " ftp            FTP and FTPS protocol",
        " gopher         GOPHER and GOPHERS protocol",
        " grpc           gRPC and gRPC over TLS protocol (extended)",
        " gs             Google Cloud Storage protocol (extended)",
        " http           HTTP and HTTPS protocol",
        " imap           IMAP and IMAPS protocol",
        " kafka          Kafka and Kafka over TLS protocol (extended)",
        " ldap           LDAP protocol",
        " limits         Connection, time and size limits",
        " logging        Log levels, tracing and the log file",
        " mail           Mail domains, mailboxes and aliases",
        " masque         MASQUE proxy over HTTP/3 protocol (extended)",
        " mcp            MCP over Streamable HTTP and over TLS protocol (extended)",
        " memcached      Memcached and Memcacheds protocol (extended)",
        " messages       Topics, queues and topic access",
        " mqtt           MQTT and MQTTS protocol",
        " mqtt5          MQTT 5.0 protocol: mqtt5, mqtt5s and mqtt5+ws (extended)",
        " nats           NATS and NATSS protocol (extended)",
        " oci            OCI registry protocol (extended)",
        " pop3           POP3 and POP3S protocol",
        " proxy          HTTP and HTTPS proxy",
        " redis          Redis and Rediss protocol (extended)",
        " rtsp           RTSP protocol",
        " s3             Amazon S3 protocol (extended)",
        " security       Options that widen what a peer may do",
        " signalr        SignalR and SignalR over TLS protocol (extended)",
        " smb            SMB and SMBS protocol",
        " smtp           SMTP and SMTPS protocol",
        " socketio       Socket.IO and Socket.IO over TLS protocol (extended)",
        " socks          SOCKS4, SOCKS4a, SOCKS5 and SOCKS5h proxy protocol",
        " ssh            SSH protocol",
        " stomp          STOMP and STOMPS protocol (extended)",
        " surl           The command line tool itself",
        " syslog         Syslog and syslog over TLS collector (extended)",
        " telnet         TELNET protocol",
        " testing        Options for tests; loosening ones warn",
        " tftp           TFTP protocol",
        " tls            TLS certificates and versions",
        " websocket      WebSocket protocol",
        " webtransport   WebTransport over HTTP/3 protocol (extended)",
        " wireguard      WireGuard peer over UDP protocol (extended)",
        " xmpp           XMPP and XMPPS protocol (extended)",
    ];

    // ADR-0034 decision 5's paragraphs, as --help testing and each option's page lay them out.

    private static readonly string[] AllowAnonymousExplanationLines =
    [
        "        Accepts requests and logins without checking credentials. For example,",
        "        HTTP serves a request as anonymous and sends no challenge, MQTT answers",
        "        every well-formed CONNECT with CONNACK 0 whatever credentials it",
        "        carries, SMTP takes mail and IMAP and POP3 open mailboxes with no",
        "        login, FTP logs every USER and PASS in, and SSH logs every client in,",
        "        with any credential or none; the other servers whose help pages list",
        "        this option let a client in without an account too. Some checks and",
        "        refusals stay. --auth still decides which SASL mechanisms and APOP are",
        "        served. With --keytab, a Kerberos ticket must still check against its",
        "        keys. SASL external still needs a TLS client certificate, and an LDAP",
        "        DIGEST-MD5 or NTLM bind, GSS-SPNEGO's NTLM included, still needs the",
        "        account's password. S3 and Cloud Storage check a signature that is sent",
        "        and accept only a signed write. Azure Storage checks a signature or",
        "        bearer token that is sent, refuses a bearer token over plain HTTP",
        "        without --allow-plaintext-auth, and accepts a write only with one of",
        "        the two. An OCI registry issues only pull tokens, so nothing can be",
        "        pushed. MCP refuses its OAuth password logins and an Authorization",
        "        other than Bearer, gRPC one other than Basic or Bearer, WebTransport",
        "        NTLM and Negotiate, and NATS an NKey or JWT login. TLS client",
        "        certificates, TLS-SRP and coaps pre-shared keys are checked as before,",
        "        and xmpp with a certificate still requires STARTTLS without",
        "        --allow-plaintext-auth. A test uses it to fetch or publish without",
        "        setting up accounts. It is not the default because anyone who can reach",
        "        a listener can then, with no login, read what surl serves, send and",
        "        read mail, and publish and subscribe, held back only by what",
        "        --share-access and --topic-access grant; uploading files still needs",
        "        --allow-uploads. surl warns on every start while it is on, from the",
        "        info log level up.",
    ];

    private static readonly string[] AllowPlaintextAuthExplanationLines =
    [
        "        Accepts passwords and tokens sent over an unencrypted connection, which",
        "        surl refuses unchecked by default. For example, HTTP Basic and Bearer",
        "        over http:// and an MQTT password over mqtt:// are checked instead of",
        "        refused unchecked (403 Forbidden, CONNACK 5), Basic and Bearer are",
        "        offered in a 401 over http://, SMTP offers PLAIN and LOGIN over smtp://",
        "        and IMAP accepts LOGIN and offers PLAIN and LOGIN over imap:// without",
        "        STARTTLS, POP3 offers USER, PLAIN and LOGIN over pop3:// without STLS,",
        "        and an FTP password over ftp:// without AUTH TLS is checked instead of",
        "        refused (530); the other servers whose help pages list this option",
        "        likewise take a password or token sent in clear. It also leaves",
        "        STARTTLS optional on xmpp, whose listen URL then needs no certificate,",
        "        and --user-ldap's ;plaintext is refused without it. A test uses it to",
        "        log in without a certificate. It is not the default because anyone who",
        "        can watch the network reads the password as it is sent. surl warns on",
        "        every start while it is on, from the info log level up.",
    ];

    private static readonly string[] AuthExplanationLines =
    [
        "        Sets the authentication methods surl accepts and offers, a",
        "        comma-separated list in any case. For HTTP: negotiate, ntlm, digest,",
        "        basic, bearer and aws-sigv4. The HTTP, RTSP, WebSocket, DNS over HTTPS",
        "        and SignalR servers judge logins by these, and so does WebTransport,",
        "        which serves neither ntlm nor negotiate; gRPC takes only basic and",
        "        bearer of them, and MCP and Cloud Storage only bearer. It does not",
        "        decide MCP's OAuth password logins, the tokens MCP issues itself or a",
        "        Cloud Storage signature. For SASL logins to the SMTP, IMAP, POP3, LDAP,",
        "        AMQP 0-9-1, AMQP 1.0, Kafka, XMPP and MQTT 5.0 servers, each mechanism",
        "        by its name in lower case, as curl's login option AUTH=<mech> names it:",
        "        gssapi, scram-sha-256, scram-sha-512, scram-sha-1, ntlm, digest-md5,",
        "        cram-md5, plain, login, oauthbearer, xoauth2 and external, and apop for",
        "        POP3's APOP. The MQTT 5.0 server (mqtt5, mqtt5s and mqtt5+ws) runs only",
        "        scram-sha-256 and scram-sha-1, as a CONNECT's Authentication Method,",
        "        and only when --auth names them. Kafka runs only plain, scram-sha-256",
        "        and scram-sha-512, and XMPP only scram-sha-256, scram-sha-1 and plain.",
        "        LDAP also offers GSS-SPNEGO when negotiate is accepted. It does not",
        "        decide a password sent outside HTTP and SASL: IMAP's LOGIN, POP3's USER",
        "        and PASS, an LDAP simple bind or an MQTT 5.0 CONNECT's password. For",
        "        SMB: ntlmv1, the only login curl makes in an SMB session setup;",
        "        accepting ntlm never accepts it. external logs in as the TLS client",
        "        certificate --cacert verifies, so it is offered only on a connection",
        "        that sent one. gssapi logs in with a Kerberos ticket checked against",
        "        the --keytab keys, as the account named for the ticket's client",
        "        principal, such as user@EXAMPLE.COM, and is offered first; a start that",
        "        gives it without --keytab is refused (exit code 2). surl refuses a word",
        "        outside the list as an option badly used (exit code 2). A test uses it",
        "        to offer one method alone, such as --auth digest for curl's --digest.",
        "        ntlm and negotiate are not in the default because an NTLM response is",
        "        built on MD4 and HMAC-MD5 of the password and is open to relay and",
        "        offline cracking, and Negotiate carries NTLM; ntlmv1 is not because its",
        "        responses are DES over the bare MD4 hash of the password, open to",
        "        offline cracking by anyone who sees one; gssapi is not because it needs",
        "        --keytab; digest-md5 is not because RFC 6331 made it Historic and curl",
        "        picks it over every other mechanism; apop is not because its MD5",
        "        construction leaks password characters to anyone who can choose the",
        "        timestamp it signs. surl warns on every start while --auth is given,",
        "        from the info log level up, naming the methods it accepts.",
    ];

    private static readonly string[] AzPlaintextExplanationLines =
    [
        "        Serves every az listen URL as plain HTTP/1.1 instead of TLS from the",
        "        first byte, so it needs no --cert or --self-signed. A test uses it for",
        "        an Azure Blob client pointed at an emulator-style http:// endpoint. A",
        "        bearer token still needs --allow-plaintext-auth over it. It is not the",
        "        default because every Azure Blob endpoint is HTTPS, and anyone who can",
        "        watch the network reads every blob as it is sent. surl warns on every",
        "        start while it is on, from the info log level up.",
    ];

    private static readonly string[] HaproxyProtocolExplanationLines =
    [
        "        Every connection must start with a PROXY protocol header, which curl",
        "        --haproxy-protocol and a load balancer send, and surl believes the",
        "        client address the peer claims in it, so anything that can reach a",
        "        listener can claim any address. A connection without the header is",
        "        closed; QUIC and datagram listeners read none. A start that gives it",
        "        warns. It is not the default because only a listener that nothing but",
        "        your proxy reaches can believe that address.",
    ];

    private static readonly string[] GsPlaintextExplanationLines =
    [
        "        Serves every gs listen URL as plain HTTP/1.1 instead of TLS from the",
        "        first byte, so it needs no --cert or --self-signed. A test uses it for",
        "        a Google Cloud Storage client pointed at an emulator-style http://",
        "        endpoint. A bearer token still needs --allow-plaintext-auth over it. It",
        "        is not the default because every Google Cloud Storage endpoint is",
        "        HTTPS, and anyone who can watch the network reads every object as it is",
        "        sent. surl warns on every start while it is on, from the info log level",
        "        up.",
    ];

    private static readonly string[] OciPlaintextExplanationLines =
    [
        "        Serves every oci listen URL as plain HTTP/1.1 instead of TLS from the",
        "        first byte, so it needs no --cert or --self-signed, and its token realm",
        "        is http://<authority>/token. A test uses it for a registry client",
        "        pointed at an http:// registry (an insecure registry). Passwords and",
        "        tokens still need --allow-plaintext-auth over it. It is not the default",
        "        because every registry endpoint is HTTPS, and anyone who can watch the",
        "        network reads every image as it is sent. surl warns on every start",
        "        while it is on, from the info log level up.",
    ];

    private static readonly string[] S3PlaintextExplanationLines =
    [
        "        Serves every s3 listen URL as plain HTTP/1.1 instead of TLS from the",
        "        first byte, so it needs no --cert or --self-signed. A test uses it for",
        "        an S3 client pointed at an http:// custom endpoint",
        "        (AWS_ENDPOINT_URL=http://...). Requests are still signed and checked",
        "        with AWS Signature Version 4, which sends no secret, so",
        "        --allow-plaintext-auth is not needed with it. It is not the default",
        "        because every S3 endpoint is HTTPS, and anyone who can watch the",
        "        network reads every object as it is sent. surl warns on every start",
        "        while it is on, from the info log level up.",
    ];

    private static readonly string[] SelfSignedExplanationLines =
    [
        "        Serves a throwaway self-signed certificate, made at start, for a listen",
        "        URL of a scheme that starts with TLS (such as https) when no --cert is",
        "        given; without it, without --cert and without TLS-SRP (--tlsauthtype",
        "        SRP or --tlsuser), such a URL is refused at start. TLS-SRP secures TCP",
        "        only, so a webtransport or DNS over QUIC URL, or a coaps one with no",
        "        account, needs --cert or --self-signed even then. A test uses it to",
        "        serve a secure scheme without a certificate file; curl then needs -k.",
        "        It is not the default because no client can verify the certificate, so",
        "        a client cannot tell surl from anyone else on the path. It cannot be",
        "        used with --cert. surl warns when it makes the certificate, from the",
        "        info log level up.",
    ];

    private static readonly string[] ControlExplanationLines =
    [
        "        Asks for the test control endpoint on an http listen URL on loopback",
        "        (localhost, 127.0.0.0/8 or ::1; port 0 allowed), through which a test",
        "        suite not written in .NET will query events, set faults and seed,",
        "        reset, snapshot and restore stores over HTTP and JSON; surl serves it.",
        "        It needs --control-token-file <file>, whose first line is the bearer",
        "        token every request must send; surl never generates or prints one. A",
        "        test uses it to drive surl from outside .NET. It is not the default",
        "        because whoever holds the token can change this server's files, mail,",
        "        messages, accounts and faults.",
    ];

    private static readonly string[] OAuth2SeedExplanationLines =
    [
        "        Makes every OAuth 2.0 token, code and device code, and the signing key",
        "        made at start, come from the seed, so a test that starts twice with the",
        "        same seed gets the same claims and the same JWKS. It is not",
        "        --random-seed, which never seeds a secret. A seeded provider's tokens",
        "        can be guessed by anyone who knows the seed, so a start writes a",
        "        warning.",
    ];

    private static readonly string[] WireGuardAcceptAnyPeerExplanationLines =
    [
        "        Lets any client key open a tunnel to the WireGuard peer and leaves the",
        "        inner addresses a client may use unchecked, so a test needs no",
        "        --wireguard-peer for each client it starts. It is not the default",
        "        because anyone who can reach the UDP port and knows the peer's public",
        "        key can then open a tunnel and reach every server served inside it.",
        "        surl warns on every start while it is on, from the info log level up.",
    ];

    private static readonly string[] OdohProxyInsecureExplanationLines =
    [
        "        Lets the Oblivious DoH proxy accept any certificate from its target,",
        "        which is how it reaches a surl target served with --self-signed. It is",
        "        not the default because a proxy that trusts any certificate can be made",
        "        to send sealed queries to an impostor. surl warns on every start while",
        "        it is on, from the info log level up.",
    ];

    private static readonly string[] OhttpRelayInsecureExplanationLines =
    [
        "        Lets an Oblivious HTTP relay accept any certificate from an https",
        "        gateway, which is how it reaches a surl gateway served with",
        "        --self-signed. It is not the default because a relay that trusts any",
        "        certificate can be made to send sealed requests to an impostor, so a",
        "        start writes a warning.",
    ];

    private static readonly string[] DpopSeedExplanationLines =
    [
        "        Makes the DPoP nonces the server issues come from the seed, so a test",
        "        that starts twice with the same seed is sent the same nonces. It is not",
        "        --random-seed, which never seeds a secret. A nonce only limits replay",
        "        and is not a credential, but a seeded one can be guessed by anyone who",
        "        knows the seed, so a start writes a warning.",
    ];

    private static readonly string[] OhttpSeedExplanationLines =
    [
        "        Makes the Oblivious HTTP gateway's key (unless --ohttp-key gives it)",
        "        and every response nonce come from the seed, so a test that starts",
        "        twice with the same seed fetches the same key configuration. It is not",
        "        --random-seed, which never seeds a secret. A seeded key can be guessed",
        "        by anyone who knows the seed, so a start writes a warning.",
    ];

    private static readonly string[] PrivacyPassSeedExplanationLines =
    [
        "        Makes the Privacy Pass issuer's key (unless --privacy-pass-key gives",
        "        it) and the nonces of tokens a test mints come from the seed, so a test",
        "        that starts twice with the same seed gets the same key, key ID and",
        "        directory. It is not --random-seed, which never seeds a secret. A",
        "        seeded key can be guessed by anyone who knows the seed, so a start",
        "        writes a warning.",
    ];

    private static readonly string[] OdohSeedExplanationLines =
    [
        "        Makes the Oblivious DoH target's key (unless --odoh-key gives it) and",
        "        every response nonce come from the seed, so a test that starts twice",
        "        with the same seed fetches the same configuration. It is not",
        "        --random-seed, which never seeds a secret. A seeded key can be guessed",
        "        by anyone who knows the seed, so a start writes a warning.",
    ];

    private static readonly string[] WireGuardSeedExplanationLines =
    [
        "        Makes the WireGuard peer's generated private key, ephemeral keys,",
        "        sender indexes and cookie secrets come from the seed, so a test that",
        "        starts twice with the same seed gets the same public key line. It is",
        "        not --random-seed, which never seeds a secret. A seeded key can be",
        "        guessed by anyone who knows the seed, so a start writes a warning.",
    ];

    private static readonly string[] WebDavExplanationLines =
    [
        "        Lets the http and https servers answer WebDAV (RFC 4918): OPTIONS, GET,",
        "        HEAD and PROPFIND, and under --allow-uploads also PUT, MKCOL, DELETE,",
        "        COPY, MOVE, PROPPATCH, LOCK and UNLOCK. PROPFIND takes Depth 0 or 1 on",
        "        the served folder and is answered 207 Multi-Status. A test uses it to",
        "        list and change a folder a client treats as a WebDAV collection. It is",
        "        not the default because a PROPFIND of Depth 1 lists a folder's members",
        "        whatever --list-directories says, so a start without --list-directories",
        "        writes a warning.",
    ];

    private static readonly string[] ControlTokenFileExplanationLines =
    [
        "        Names the file whose first line, without its line end, is the bearer",
        "        token every request to the --control endpoint must send; it is refused",
        "        without --control, and --control is refused without it. A test writes",
        "        its own token there so only it can drive surl. It is not the default",
        "        because surl never generates a token: printing one would print a",
        "        secret.",
    ];

    private static readonly string[] FaultExplanationLines =
    [
        "        Adds a fault rule that makes surl misbehave on purpose: delay",
        "        (ms=<0-600000>, at accept or stage=command), drop the connection (at",
        "        accept, stage=command, or after-bytes=<n> sent, ended with close=reset",
        "        (the default) or close=graceful, which needs after-bytes above 0; with",
        "        stage=command, after-bytes=<n> cuts an http or https response after n",
        "        body bytes), refuse-login, error (a reply=<code text> that fits the",
        "        scheme's error shape, with scheme= or listener=; an HTTP error may add",
        "        body=<text>, the answer's text/plain body) or out-of-space. Keys",
        "        listener, scheme, account, path and command scope it, and",
        "        times=<1-1000000> limits how often it applies; repeat it for more",
        "        rules, at most 256. A test uses it to check how its client copes with a",
        "        slow, failing or full server. It is not the default because a server",
        "        that misbehaves on purpose looks broken to every other client.",
    ];

    private static readonly string[] ThrowawayEchKeyExplanationLines =
    [
        "        Asks for a throwaway Encrypted Client Hello (ECH) key for this public",
        "        name, made at start, written nowhere and gone with the server, so a",
        "        test needs no RFC 9934 key file. It is not the default because no",
        "        client can know the key beforehand. It cannot be used with --ech-key,",
        "        TLS-SRP or --tls-max below 1.3. TLS and QUIC listeners serve ECH with",
        "        it; coaps listeners do not. surl writes the ECHConfigList a client is",
        "        given to the start log, from the info log level up.",
    ];

    private static readonly string[] ThrowawayHostKeyExplanationLines =
    [
        "        Makes a throwaway RSA 3072-bit SSH host key at start for an scp or sftp",
        "        listen URL when no --hostkey is given; without it, and without",
        "        --hostkey, such a URL is refused at start. A test uses it to serve SSH",
        "        without a key file; curl then needs the key's SHA-256 hash pinned, or",
        "        -k. It is not the default because no client can know the key",
        "        beforehand, so a client cannot tell surl from anyone else on the path.",
        "        It cannot be used with --hostkey. surl warns when it makes the key,",
        "        from the info log level up, naming the hash to pin.",
    ];

    // --help with no subject.

    [TestMethod]
    [DataRow(null, DisplayName = "No subject")]
    [DataRow("", DisplayName = "Empty subject")]
    public void Answer_NoSubject_IsTheShortListAndThePointerLines(string? subject)
    {
        var answer = HelpText.Answer(subject);

        AssertOutput(
            answer,
            "Usage: surl [options...] <url>...",
            "     --aihelp <topic>         Markdown help for AI agents",
            "     --allow-uploads          Accept uploads into served files",
            "     --cert <file>            Server certificate file",
            "     --directory <directory>  Data directory, else in memory",
            " -h, --help <subject>         Get help for commands",
            "     --key <file>             Private key for --cert",
            "     --list-directories       Answer directory listings",
            " -s, --silent                 Silent mode",
            " -u, --user <user:password>   Add an account (repeatable)",
            "     --user-file <file>       Read accounts from a file",
            " -v, --verbose                Log every exchange event",
            " -V, --version                Show version number and quit",
            "",
            "This is not the full help; this menu is split into categories.",
            "Use \"--help category\" to get an overview of all categories, which are:",
            "amqp, amqp1, auth, azure-storage, coap, compression, content, dict, dns, ftp,",
            "gopher, grpc, gs, http, imap, kafka, ldap, limits, logging, mail, masque, mcp,",
            "memcached, messages, mqtt, mqtt5, nats, oci, pop3, proxy, redis, rtsp, s3,",
            "security, signalr, smb, smtp, socketio, socks, ssh, stomp, surl, syslog,",
            "telnet, testing, tftp, tls, websocket, webtransport, wireguard, xmpp.",
            "Use \"--help all\" to list all options",
            "Use \"--help [option]\" to view documentation for a given option");
    }

    // --help all and --help category.

    [TestMethod]
    [DataRow("all")]
    [DataRow("ALL", DisplayName = "Any case")]
    public void Answer_All_ListsEveryOptionWithDescriptionsInColumn38(string subject)
    {
        var answer = HelpText.Answer(subject);

        AssertOutput(
            answer,
            Row(38, "    --abstract-unix-socket <name>", "Listen on an abstract socket (Linux)"),
            Row(38, "    --accept-ch <hints>", "Advertise client hints (repeatable)"),
            Row(38, "    --add-header <field>", "Add a response field (repeatable)"),
            Row(38, "    --aihelp <topic>", "Markdown help for AI agents"),
            Row(38, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(38, "    --allow-peer-links", "Let a peer make links"),
            Row(38, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(38, "    --allow-tcp-forwarding", "Allow SSH TCP forwarding (warns)"),
            Row(38, "    --allow-uploads", "Accept uploads into served files"),
            Row(38, "    --allow-weak-ssh-algorithms", "Offer weak SSH algorithms (warns)"),
            Row(38, "    --allow-zone-transfer", "Answer DNS zone transfers (AXFR, IXFR)"),
            Row(38, "    --auth <methods>", "Authentication methods accepted"),
            Row(38, "    --authorized-keys <user:file>", "SSH public keys a user may use"),
            Row(38, "    --az-plaintext", "Serve az as plain HTTP (warns)"),
            Row(38, "    --bucket <name>=<path>", "Map a bucket to a path (repeatable)"),
            Row(38, "    --cacert <file>", "CA certificates for client certs"),
            Row(38, "    --cert <file>", "Server certificate file"),
            Row(38, "    --cert-type <type>", "Format of --cert: PEM, DER or P12"),
            Row(38, "    --compression-dictionary <path>", "Serve a dictionary (repeatable)"),
            Row(38, "-K, --config <file>", "Read options from a file (repeatable)"),
            Row(38, "    --control <listen URL>", "Serve the test control endpoint"),
            Row(38, "    --control-token-file <file>", "Bearer token file for --control"),
            Row(38, "    --critical-ch <hints>", "Mark hints critical (repeatable)"),
            Row(38, "    --directory <directory>", "Data directory, else in memory"),
            Row(38, "    --dns-transport <list>", "DNS transports to serve"),
            Row(38, "    --dpop-alg <name>", "Allowed DPoP signature (repeatable)"),
            Row(38, "    --dpop-bind <jkt>", "Bind DPoP tokens to a key (repeatable)"),
            Row(38, "    --dpop-iat-window <n>", "Seconds a proof's iat may be off"),
            Row(38, "    --dpop-nonce", "Demand a DPoP server nonce"),
            Row(38, "    --dpop-nonce-lifetime <n>", "Seconds a DPoP nonce is current"),
            Row(38, "    --dpop-required", "Take tokens only with a DPoP proof"),
            Row(38, "    --dpop-seed <n>", "Repeatable DPoP nonces (warns)"),
            Row(38, "    --ech-key <file>", "ECH key file, RFC 9934 (repeatable)"),
            Row(38, "    --fault <kind>[;<key>=<value>]", "Misbehave on purpose (repeatable)"),
            Row(38, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(38, "    --group <name>=<member>,...", "Name a group of accounts (repeatable)"),
            Row(38, "    --gs-plaintext", "Serve gs as plain HTTP (warns)"),
            Row(38, "    --haproxy-protocol", "Trust PROXY protocol headers (warns)"),
            Row(38, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(38, "-h, --help <subject>", "Get help for commands"),
            Row(38, "    --hostcert <file>", "SSH host certificate file"),
            Row(38, "    --hostkey <file>", "SSH host private key file"),
            Row(38, "    --http3", "Also serve HTTP/3 over QUIC on https"),
            Row(38, "    --idle-timeout <seconds>", "Close an exchange idle this long"),
            Row(38, "    --kafka-fetch-compression <codec>", "Codec of fetched Kafka record batches"),
            Row(38, "    --key <file>", "Private key for --cert"),
            Row(38, "    --key-type <type>", "Format of --key: PEM or DER"),
            Row(35, "    --keytab <file>", "Read Kerberos service keys from a keytab file"),
            Row(38, "    --list-directories", "Answer directory listings"),
            Row(38, "    --log-file <file>", "Append the log to <file>"),
            Row(38, "    --log-level <level>", "Set the log level"),
            Row(38, "    --mail-alias <alias>=<to>,...", "Forward an address (repeatable)"),
            Row(38, "    --mail-catch-all <domain>=<to>", "Catch unknown addresses (repeatable)"),
            Row(38, "    --mail-delivered-to", "Write Delivered-To lines into stored mail"),
            Row(38, "    --mail-domain <domain>", "Serve mail for a domain (repeatable)"),
            Row(38, "    --mailbox <address>:<password>[;...]", "Add a mailbox and login (repeatable)"),
            Row(38, "    --mailbox-file <file>", "Read mailboxes from CSV (repeatable)"),
            Row(38, "-M, --manual", "Display the full manual"),
            Row(38, "    --masque-address <address>", "MASQUE proxy's own tunnel address"),
            Row(38, "    --masque-client-address <address>", "Address a MASQUE client is assigned"),
            Row(38, "    --max-connections <number>", "Connections at once, all listeners"),
            Row(38, "    --max-connections-per-address <number>", "Connections at once per address"),
            Row(38, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(38, "    --max-line <bytes>", "Longest command line accepted"),
            Row(38, "    --max-message <bytes>", "Largest framed message accepted"),
            Row(38, "    --max-request-head <bytes>", "Largest HTTP or RTSP request head"),
            Row(38, "-m, --max-time <seconds>", "Longest time one exchange may take"),
            Row(38, "    --mqtt-hold-subscription <count>", "Hold a subscribe open for live publishes"),
            Row(38, "    --mqtt5-disconnect-after-retained", "End a subscribe after retained messages"),
            Row(38, "    --named-pipe <name>", "Listen on a Windows named pipe"),
            Row(38, "    --oauth2-allow-http", "Serve OAuth 2.0 on plain http (warns)"),
            Row(38, "    --oauth2-allow-plain-pkce", "Accept the plain PKCE method (warns)"),
            Row(38, "    --oauth2-client <id:secret>", "Add an OAuth 2.0 client (repeatable)"),
            Row(38, "    --oauth2-issuer <url>", "Issuer of OpenID Connect tokens"),
            Row(38, "    --oauth2-public-client <id>", "Add a secretless OAuth 2.0 client"),
            Row(38, "    --oauth2-redirect-uri <id=uri>", "Register a client redirect URI"),
            Row(38, "    --oauth2-refresh-lifetime <n>", "Seconds a refresh token lives"),
            Row(38, "    --oauth2-seed <n>", "Repeatable OAuth 2.0 tokens (warns)"),
            Row(38, "    --oauth2-signing-key <file>", "PEM key that signs OpenID tokens"),
            Row(38, "    --oauth2-token-format <word>", "Make access tokens opaque or jwt"),
            Row(38, "    --oauth2-token-lifetime <n>", "Seconds an OAuth 2.0 token lives"),
            Row(38, "    --oauth2-token-path <path>", "Path of the OAuth 2.0 token endpoint"),
            Row(38, "    --oauth2-user <account;claim=v>", "Make an account an OpenID user"),
            Row(38, "    --oci-plaintext", "Serve oci as plain HTTP (warns)"),
            Row(38, "    --odoh-key <file>", "Oblivious DoH target's key file"),
            Row(38, "    --odoh-proxy", "Forward Oblivious DoH as a proxy"),
            Row(38, "    --odoh-proxy-insecure", "Trust any Oblivious DoH cert (warns)"),
            Row(38, "    --odoh-seed <n>", "Repeatable Oblivious DoH key (warns)"),
            Row(38, "    --odoh-target", "Answer Oblivious DoH as a target"),
            Row(38, "    --ohttp-gateway <path>", "Serve Oblivious HTTP at a path"),
            Row(38, "    --ohttp-key <file>", "Oblivious HTTP gateway's key file"),
            Row(38, "    --ohttp-relay <path>=<URL>", "Relay Oblivious HTTP (repeatable)"),
            Row(38, "    --ohttp-relay-insecure", "Trust any OHTTP gateway cert (warns)"),
            Row(38, "    --ohttp-seed <n>", "Repeatable OHTTP gateway key (warns)"),
            Row(38, "    --otlp-path-prefix <path>", "Path before OTLP /v1/ paths"),
            Row(38, "    --otlp-receiver", "Receive OTLP/HTTP telemetry"),
            Row(38, "    --pass <phrase>", "Passphrase for --key and --hostkey"),
            Row(38, "    --privacy-pass-issuer", "Host a Privacy Pass issuer"),
            Row(38, "    --privacy-pass-issuer-name <name>", "The issuer name in each challenge"),
            Row(38, "    --privacy-pass-issuer-path <path>", "Path the issuer takes token requests at"),
            Row(38, "    --privacy-pass-key <file>", "Privacy Pass issuer's private key (PEM)"),
            Row(38, "    --privacy-pass-seed <n>", "Repeatable Privacy Pass key (warns)"),
            Row(38, "    --privacy-pass-token-key <file>", "Token key an origin trusts"),
            Row(38, "    --privacy-pass-type <type>", "Privacy Pass token type (repeatable)"),
            Row(38, "    --privacy-pass-voprf-key <file>", "Type 1 issuer's secret key (hex)"),
            Row(38, "-x, --proxy <listen URL>", "Add a proxy listener (repeatable)"),
            Row(38, "    --proxy-allow-origin <address>", "Let the proxy reach more origins"),
            Row(38, "    --proxy-auth <methods>", "Methods the proxy accepts"),
            Row(38, "-U, --proxy-user <user:password>", "Add a proxy account (repeatable)"),
            Row(38, "    --proxy-user-file <file>", "Read proxy accounts from a file"),
            Row(38, "    --queue <name>[;durable]", "Create a named message queue (repeatable)"),
            Row(38, "    --random-seed <n>", "Seed non-secret identifiers"),
            Row(38, "    --require-private-token <path>", "Need a Privacy Pass token (repeatable)"),
            Row(38, "    --resumable-upload-lifetime <n>", "Seconds an idle resumable upload lasts"),
            Row(38, "    --resumable-uploads", "Accept tus and draft resumable uploads"),
            Row(38, "    --s3-plaintext", "Serve s3 as plain HTTP (warns)"),
            Row(38, "    --seed <store>:<op>[;...]", "Seed a store before serving (repeatable)"),
            Row(38, "    --self-signed", "Throwaway certificate (warns)"),
            Row(38, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(38, "    --set-cookie <cookie>", "Set a cookie on HTTP replies (repeatable)"),
            Row(38, "    --share <name>=<path>[;...]", "Serve a folder as a share (repeatable)"),
            Row(38, "    --share-access <share>=<member>:<r/rw>,...", "Share grants (repeatable)"),
            Row(38, "    --shared-folder <name>=<who>,...", "Share an IMAP folder (repeatable)"),
            Row(38, "-S, --show-error", "Show error even when -s is used"),
            Row(38, "    --shutdown-grace <seconds>", "Time a stop waits for exchanges"),
            Row(38, "-s, --silent", "Silent mode"),
            Row(38, "    --srp-groups <file>", "TLS-SRP groups, GnuTLS tpasswd.conf"),
            Row(38, "    --srp-verifiers <file>", "TLS-SRP accounts, GnuTLS tpasswd file"),
            Row(38, "    --sse <path>=<file>", "Serve a file as events (repeatable)"),
            Row(38, "    --ssh-ciphers <names>", "Offer only these SSH ciphers"),
            Row(38, "    --ssh-macs <names>", "Offer only these SSH MACs"),
            Row(38, "    --syslog-transport <list>", "Transports of syslog URLs"),
            Row(38, "    --tcp-forwarding-destination <dest>", "Widen SSH forwarding destinations"),
            Row(41, "    --throwaway-ech-key <public-name>", "Throwaway ECH key for a name"),
            Row(38, "    --throwaway-hostkey", "Throwaway SSH host key (warns)"),
            Row(38, "    --tls-max <version>", "Highest TLS version accepted"),
            Row(38, "    --tlsauthtype <type>", "Serve TLS-SRP: SRP is the only type"),
            Row(38, "    --tlspassword <password>", "TLS-SRP password (needs --tlsuser)"),
            Row(38, "    --tlsuser <name>", "TLS-SRP user name (needs --tlspassword)"),
            Row(38, "    --tlsv1.0", "Accept TLS 1.0 or later"),
            Row(38, "    --tlsv1.1", "Accept TLS 1.1 or later"),
            Row(38, "    --tlsv1.2", "Accept TLS 1.2 or later (default)"),
            Row(38, "    --tlsv1.3", "Accept TLS 1.3 or later"),
            Row(38, "    --topic <filter>[;...]", "Declare a message topic (repeatable)"),
            Row(38, "    --topic-access <filter>=<member>:<right>,...", "Topic grants (repeatable)"),
            Row(38, "    --topic-map <scheme>:<name>=<scheme>:<name>", "Alias a topic (repeatable)"),
            Row(38, "    --trace <file>", "Write a debug trace to <file>"),
            Row(38, "    --trace-ascii <file>", "Like --trace, but without hex"),
            Row(38, "    --trace-time", "Add time stamps to log lines"),
            Row(38, "    --unix-socket <path>", "Listen on a Unix domain socket file"),
            Row(38, "    --url <listen URL>", "Add a listen URL (repeatable)"),
            Row(38, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(38, "    --user-file <file>", "Read accounts from a file"),
            Row(38, "    --user-ldap <ldap-url>[;...]", "Check logins against LDAP"),
            Row(38, "    --vary <variant>", "Serve a file by a field (repeatable)"),
            Row(38, "-v, --verbose", "Log every exchange event"),
            Row(38, "-V, --version", "Show version number and quit"),
            Row(38, "    --vm-socket <endpoint>", "Listen on a Hyper-V socket or vsock"),
            Row(38, "    --webdav", "Answer WebDAV requests (warns)"),
            Row(38, "    --wireguard-accept-any-peer", "Accept any WireGuard client (warns)"),
            Row(38, "    --wireguard-address <address>", "WireGuard peer's own tunnel address"),
            Row(38, "    --wireguard-mtu <n>", "WireGuard tunnel MTU"),
            Row(38, "    --wireguard-peer <key>[,<address>]", "Allow a WireGuard client (repeatable)"),
            Row(38, "    --wireguard-preshared-key <key>=<file>", "Preshared key file (repeatable)"),
            Row(38, "    --wireguard-private-key <file>", "WireGuard peer's private key file"),
            Row(38, "    --wireguard-seed <n>", "Repeatable WireGuard keys (warns)"),
            Row(38, "-w, --write-out <format>", "Print <format> after each exchange"),
            Row(38, "    --ws-echo", "Echo client messages, not the path"),
            Row(38, "    --ws-extended-connect <version>", "WebSocket over h2 or h3 (repeatable)"),
            Row(38, "    --ws-subprotocol <name>", "Speak a WebSocket subprotocol (repeatable)"),
            Row(38, "    --ws-subprotocol-required", "Refuse offers naming none served"));
    }

    [TestMethod]
    [DataRow("category")]
    [DataRow("Category", DisplayName = "Any case")]
    public void Answer_Category_ListsEveryCategory(string subject) =>
        AssertOutput(HelpText.Answer(subject), CategoryListLines);

    [TestMethod]
    [DataRow("nosuch")]
    [DataRow("silent", DisplayName = "An option name without its dashes")]
    [DataRow("important", DisplayName = "A category curl keeps hidden")]
    [DataRow("http://127.0.0.1:1/", DisplayName = "A listen URL")]
    public void Answer_UnknownSubject_IsTheUnknownCategoryLineThenTheCategoryList(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            ["Unknown category provided, here is a list of all categories:", "", .. CategoryListLines]);

    // --help <category>.

    [TestMethod]
    public void Answer_Auth_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("auth"),
            "auth: Accounts and authentication methods",
            Row(38, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(38, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(38, "    --auth <methods>", "Authentication methods accepted"),
            Row(38, "    --authorized-keys <user:file>", "SSH public keys a user may use"),
            Row(38, "    --dpop-alg <name>", "Allowed DPoP signature (repeatable)"),
            Row(38, "    --dpop-bind <jkt>", "Bind DPoP tokens to a key (repeatable)"),
            Row(38, "    --dpop-iat-window <n>", "Seconds a proof's iat may be off"),
            Row(38, "    --dpop-nonce", "Demand a DPoP server nonce"),
            Row(38, "    --dpop-nonce-lifetime <n>", "Seconds a DPoP nonce is current"),
            Row(38, "    --dpop-required", "Take tokens only with a DPoP proof"),
            Row(38, "    --dpop-seed <n>", "Repeatable DPoP nonces (warns)"),
            Row(38, "    --group <name>=<member>,...", "Name a group of accounts (repeatable)"),
            Row(38, "    --hostcert <file>", "SSH host certificate file"),
            Row(38, "    --hostkey <file>", "SSH host private key file"),
            Row(35, "    --keytab <file>", "Read Kerberos service keys from a keytab file"),
            Row(38, "    --mailbox <address>:<password>[;...]", "Add a mailbox and login (repeatable)"),
            Row(38, "    --mailbox-file <file>", "Read mailboxes from CSV (repeatable)"),
            Row(38, "    --oauth2-allow-http", "Serve OAuth 2.0 on plain http (warns)"),
            Row(38, "    --oauth2-allow-plain-pkce", "Accept the plain PKCE method (warns)"),
            Row(38, "    --oauth2-client <id:secret>", "Add an OAuth 2.0 client (repeatable)"),
            Row(38, "    --oauth2-issuer <url>", "Issuer of OpenID Connect tokens"),
            Row(38, "    --oauth2-public-client <id>", "Add a secretless OAuth 2.0 client"),
            Row(38, "    --oauth2-redirect-uri <id=uri>", "Register a client redirect URI"),
            Row(38, "    --oauth2-refresh-lifetime <n>", "Seconds a refresh token lives"),
            Row(38, "    --oauth2-seed <n>", "Repeatable OAuth 2.0 tokens (warns)"),
            Row(38, "    --oauth2-signing-key <file>", "PEM key that signs OpenID tokens"),
            Row(38, "    --oauth2-token-format <word>", "Make access tokens opaque or jwt"),
            Row(38, "    --oauth2-token-lifetime <n>", "Seconds an OAuth 2.0 token lives"),
            Row(38, "    --oauth2-token-path <path>", "Path of the OAuth 2.0 token endpoint"),
            Row(38, "    --oauth2-user <account;claim=v>", "Make an account an OpenID user"),
            Row(38, "    --privacy-pass-issuer", "Host a Privacy Pass issuer"),
            Row(38, "    --privacy-pass-issuer-name <name>", "The issuer name in each challenge"),
            Row(38, "    --privacy-pass-issuer-path <path>", "Path the issuer takes token requests at"),
            Row(38, "    --privacy-pass-key <file>", "Privacy Pass issuer's private key (PEM)"),
            Row(38, "    --privacy-pass-seed <n>", "Repeatable Privacy Pass key (warns)"),
            Row(38, "    --privacy-pass-token-key <file>", "Token key an origin trusts"),
            Row(38, "    --privacy-pass-type <type>", "Privacy Pass token type (repeatable)"),
            Row(38, "    --privacy-pass-voprf-key <file>", "Type 1 issuer's secret key (hex)"),
            Row(38, "    --proxy-auth <methods>", "Methods the proxy accepts"),
            Row(38, "-U, --proxy-user <user:password>", "Add a proxy account (repeatable)"),
            Row(38, "    --proxy-user-file <file>", "Read proxy accounts from a file"),
            Row(38, "    --require-private-token <path>", "Need a Privacy Pass token (repeatable)"),
            Row(38, "    --srp-groups <file>", "TLS-SRP groups, GnuTLS tpasswd.conf"),
            Row(38, "    --srp-verifiers <file>", "TLS-SRP accounts, GnuTLS tpasswd file"),
            Row(38, "    --tlspassword <password>", "TLS-SRP password (needs --tlsuser)"),
            Row(38, "    --tlsuser <name>", "TLS-SRP user name (needs --tlspassword)"),
            Row(38, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(38, "    --user-file <file>", "Read accounts from a file"),
            Row(38, "    --user-ldap <ldap-url>[;...]", "Check logins against LDAP"));

    [TestMethod]
    public void Answer_Testing_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("testing"),
            [
                "testing: Options for tests; loosening ones warn",
                Row(43, "    --allow-anonymous", "Accept most logins or none (warns)"),
                Row(43, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
                Row(43, "    --auth <methods>", "Authentication methods accepted"),
                Row(43, "    --az-plaintext", "Serve az as plain HTTP (warns)"),
                Row(43, "    --compression-dictionary <path>", "Serve a dictionary (repeatable)"),
                Row(43, "    --control <listen URL>", "Serve the test control endpoint"),
                Row(43, "    --control-token-file <file>", "Bearer token file for --control"),
                Row(43, "    --dpop-seed <n>", "Repeatable DPoP nonces (warns)"),
                Row(43, "    --fault <kind>[;<key>=<value>]", "Misbehave on purpose (repeatable)"),
                Row(43, "    --gs-plaintext", "Serve gs as plain HTTP (warns)"),
                Row(43, "    --haproxy-protocol", "Trust PROXY protocol headers (warns)"),
                Row(43, "    --oauth2-seed <n>", "Repeatable OAuth 2.0 tokens (warns)"),
                Row(43, "    --oci-plaintext", "Serve oci as plain HTTP (warns)"),
                Row(43, "    --odoh-key <file>", "Oblivious DoH target's key file"),
                Row(43, "    --odoh-proxy", "Forward Oblivious DoH as a proxy"),
                Row(43, "    --odoh-proxy-insecure", "Trust any Oblivious DoH cert (warns)"),
                Row(43, "    --odoh-seed <n>", "Repeatable Oblivious DoH key (warns)"),
                Row(43, "    --odoh-target", "Answer Oblivious DoH as a target"),
                Row(43, "    --ohttp-gateway <path>", "Serve Oblivious HTTP at a path"),
                Row(43, "    --ohttp-key <file>", "Oblivious HTTP gateway's key file"),
                Row(43, "    --ohttp-relay <path>=<URL>", "Relay Oblivious HTTP (repeatable)"),
                Row(43, "    --ohttp-relay-insecure", "Trust any OHTTP gateway cert (warns)"),
                Row(43, "    --ohttp-seed <n>", "Repeatable OHTTP gateway key (warns)"),
                Row(43, "    --otlp-path-prefix <path>", "Path before OTLP /v1/ paths"),
                Row(43, "    --otlp-receiver", "Receive OTLP/HTTP telemetry"),
                Row(43, "    --privacy-pass-seed <n>", "Repeatable Privacy Pass key (warns)"),
                Row(43, "    --random-seed <n>", "Seed non-secret identifiers"),
                Row(42, "    --resumable-upload-lifetime <n>", "Seconds an idle resumable upload lasts"),
                Row(42, "    --resumable-uploads", "Accept tus and draft resumable uploads"),
                Row(43, "    --s3-plaintext", "Serve s3 as plain HTTP (warns)"),
                Row(40, "    --seed <store>:<op>[;...]", "Seed a store before serving (repeatable)"),
                Row(43, "    --self-signed", "Throwaway certificate (warns)"),
                Row(43, "    --sse <path>=<file>", "Serve a file as events (repeatable)"),
                Row(43, "    --throwaway-ech-key <public-name>", "Throwaway ECH key for a name"),
                Row(43, "    --throwaway-hostkey", "Throwaway SSH host key (warns)"),
                Row(43, "    --webdav", "Answer WebDAV requests (warns)"),
                Row(43, "    --wireguard-accept-any-peer", "Accept any WireGuard client (warns)"),
                Row(43, "    --wireguard-address <address>", "WireGuard peer's own tunnel address"),
                Row(43, "    --wireguard-mtu <n>", "WireGuard tunnel MTU"),
                Row(43, "    --wireguard-peer <key>[,<address>]", "Allow a WireGuard client (repeatable)"),
                Row(43, "    --wireguard-preshared-key <key>=<file>", "Preshared key file (repeatable)"),
                Row(43, "    --wireguard-private-key <file>", "WireGuard peer's private key file"),
                Row(43, "    --wireguard-seed <n>", "Repeatable WireGuard keys (warns)"),
                "",
                "    --allow-anonymous",
                .. AllowAnonymousExplanationLines,
                "",
                "    --allow-plaintext-auth",
                .. AllowPlaintextAuthExplanationLines,
                "",
                "    --auth <methods>",
                .. AuthExplanationLines,
                "",
                "    --az-plaintext",
                .. AzPlaintextExplanationLines,
                "",
                "    --control <listen URL>",
                .. ControlExplanationLines,
                "",
                "    --control-token-file <file>",
                .. ControlTokenFileExplanationLines,
                "",
                "    --dpop-seed <n>",
                .. DpopSeedExplanationLines,
                "",
                "    --fault <kind>[;<key>=<value>]",
                .. FaultExplanationLines,
                "",
                "    --gs-plaintext",
                .. GsPlaintextExplanationLines,
                "",
                "    --haproxy-protocol",
                .. HaproxyProtocolExplanationLines,
                "",
                "    --oauth2-seed <n>",
                .. OAuth2SeedExplanationLines,
                "",
                "    --oci-plaintext",
                .. OciPlaintextExplanationLines,
                "",
                "    --odoh-proxy-insecure",
                .. OdohProxyInsecureExplanationLines,
                "",
                "    --odoh-seed <n>",
                .. OdohSeedExplanationLines,
                "",
                "    --ohttp-relay-insecure",
                .. OhttpRelayInsecureExplanationLines,
                "",
                "    --ohttp-seed <n>",
                .. OhttpSeedExplanationLines,
                "",
                "    --privacy-pass-seed <n>",
                .. PrivacyPassSeedExplanationLines,
                "",
                "    --s3-plaintext",
                .. S3PlaintextExplanationLines,
                "",
                "    --self-signed",
                .. SelfSignedExplanationLines,
                "",
                "    --throwaway-ech-key <public-name>",
                .. ThrowawayEchKeyExplanationLines,
                "",
                "    --throwaway-hostkey",
                .. ThrowawayHostKeyExplanationLines,
                "",
                "    --webdav",
                .. WebDavExplanationLines,
                "",
                "    --wireguard-accept-any-peer",
                .. WireGuardAcceptAnyPeerExplanationLines,
                "",
                "    --wireguard-seed <n>",
                .. WireGuardSeedExplanationLines,
                "",
            ]);

    [TestMethod]
    public void Answer_Content_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("content"),
            "content: Served files and the data directory",
            Row(45, "    --allow-uploads", "Accept uploads into served files"),
            Row(45, "    --bucket <name>=<path>", "Map a bucket to a path (repeatable)"),
            Row(45, "    --directory <directory>", "Data directory, else in memory"),
            Row(45, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(45, "    --list-directories", "Answer directory listings"),
            Row(45, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(42, "    --share <name>=<path>[;...]", "Serve a folder as a share (repeatable)"),
            Row(45, "    --share-access <share>=<member>:<r/rw>,...", "Share grants (repeatable)"));

    [TestMethod]
    public void Answer_Dict_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("dict"),
            "dict: DICT protocol",
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --max-line <bytes>", "Longest command line accepted"),
            Row(32, "    --serve-dot-files", "Serve names that start with a dot"));

    [TestMethod]
    public void Answer_Gopher_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("gopher"),
            "gopher: GOPHER and GOPHERS protocol",
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --list-directories", "Answer directory listings"),
            Row(32, "    --max-line <bytes>", "Longest command line accepted"),
            Row(32, "    --serve-dot-files", "Serve names that start with a dot"));

    [TestMethod]
    public void Answer_Http_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("http"),
            "http: HTTP and HTTPS protocol",
            Row(41, "    --accept-ch <hints>", "Advertise client hints (repeatable)"),
            Row(41, "    --add-header <field>", "Add a response field (repeatable)"),
            Row(41, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(41, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(41, "    --auth <methods>", "Authentication methods accepted"),
            Row(41, "    --compression-dictionary <path>", "Serve a dictionary (repeatable)"),
            Row(41, "    --critical-ch <hints>", "Mark hints critical (repeatable)"),
            Row(41, "    --directory <directory>", "Data directory, else in memory"),
            Row(41, "    --dpop-alg <name>", "Allowed DPoP signature (repeatable)"),
            Row(41, "    --dpop-bind <jkt>", "Bind DPoP tokens to a key (repeatable)"),
            Row(41, "    --dpop-iat-window <n>", "Seconds a proof's iat may be off"),
            Row(41, "    --dpop-nonce", "Demand a DPoP server nonce"),
            Row(41, "    --dpop-nonce-lifetime <n>", "Seconds a DPoP nonce is current"),
            Row(41, "    --dpop-required", "Take tokens only with a DPoP proof"),
            Row(41, "    --dpop-seed <n>", "Repeatable DPoP nonces (warns)"),
            Row(41, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(41, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(41, "    --http3", "Also serve HTTP/3 over QUIC on https"),
            Row(41, "    --list-directories", "Answer directory listings"),
            Row(41, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(41, "    --max-request-head <bytes>", "Largest HTTP or RTSP request head"),
            Row(41, "    --oauth2-client <id:secret>", "Add an OAuth 2.0 client (repeatable)"),
            Row(41, "    --oauth2-issuer <url>", "Issuer of OpenID Connect tokens"),
            Row(41, "    --oauth2-public-client <id>", "Add a secretless OAuth 2.0 client"),
            Row(41, "    --oauth2-redirect-uri <id=uri>", "Register a client redirect URI"),
            Row(41, "    --oauth2-refresh-lifetime <n>", "Seconds a refresh token lives"),
            Row(41, "    --oauth2-signing-key <file>", "PEM key that signs OpenID tokens"),
            Row(41, "    --oauth2-token-format <word>", "Make access tokens opaque or jwt"),
            Row(41, "    --oauth2-token-lifetime <n>", "Seconds an OAuth 2.0 token lives"),
            Row(41, "    --oauth2-token-path <path>", "Path of the OAuth 2.0 token endpoint"),
            Row(41, "    --oauth2-user <account;claim=v>", "Make an account an OpenID user"),
            Row(41, "    --ohttp-gateway <path>", "Serve Oblivious HTTP at a path"),
            Row(41, "    --ohttp-key <file>", "Oblivious HTTP gateway's key file"),
            Row(41, "    --ohttp-relay <path>=<URL>", "Relay Oblivious HTTP (repeatable)"),
            Row(41, "    --ohttp-relay-insecure", "Trust any OHTTP gateway cert (warns)"),
            Row(41, "    --ohttp-seed <n>", "Repeatable OHTTP gateway key (warns)"),
            Row(41, "    --otlp-path-prefix <path>", "Path before OTLP /v1/ paths"),
            Row(41, "    --otlp-receiver", "Receive OTLP/HTTP telemetry"),
            Row(41, "    --privacy-pass-issuer", "Host a Privacy Pass issuer"),
            Row(41, "    --privacy-pass-issuer-name <name>", "The issuer name in each challenge"),
            Row(41, "    --privacy-pass-issuer-path <path>", "Path the issuer takes token requests at"),
            Row(41, "    --privacy-pass-key <file>", "Privacy Pass issuer's private key (PEM)"),
            Row(41, "    --privacy-pass-seed <n>", "Repeatable Privacy Pass key (warns)"),
            Row(41, "    --privacy-pass-token-key <file>", "Token key an origin trusts"),
            Row(41, "    --privacy-pass-type <type>", "Privacy Pass token type (repeatable)"),
            Row(41, "    --privacy-pass-voprf-key <file>", "Type 1 issuer's secret key (hex)"),
            Row(41, "    --require-private-token <path>", "Need a Privacy Pass token (repeatable)"),
            Row(41, "    --resumable-upload-lifetime <n>", "Seconds an idle resumable upload lasts"),
            Row(41, "    --resumable-uploads", "Accept tus and draft resumable uploads"),
            Row(41, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(39, "    --set-cookie <cookie>", "Set a cookie on HTTP replies (repeatable)"),
            Row(41, "    --sse <path>=<file>", "Serve a file as events (repeatable)"),
            Row(41, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(41, "    --user-file <file>", "Read accounts from a file"),
            Row(41, "    --vary <variant>", "Serve a file by a field (repeatable)"),
            Row(41, "    --webdav", "Answer WebDAV requests (warns)"),
            Row(41, "    --ws-extended-connect <version>", "WebSocket over h2 or h3 (repeatable)"));

    [TestMethod]
    public void Answer_Limits_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("limits"),
            "limits: Connection, time and size limits",
            Row(46, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(46, "    --idle-timeout <seconds>", "Close an exchange idle this long"),
            Row(46, "    --max-connections <number>", "Connections at once, all listeners"),
            Row(46, "    --max-connections-per-address <number>", "Connections at once per address"),
            Row(46, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(46, "    --max-line <bytes>", "Longest command line accepted"),
            Row(46, "    --max-message <bytes>", "Largest framed message accepted"),
            Row(46, "    --max-request-head <bytes>", "Largest HTTP or RTSP request head"),
            Row(46, "-m, --max-time <seconds>", "Longest time one exchange may take"),
            Row(46, "    --shutdown-grace <seconds>", "Time a stop waits for exchanges"));

    [TestMethod]
    public void Answer_Logging_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("logging"),
            "logging: Log levels, tracing and the log file",
            "     --log-file <file>     Append the log to <file>",
            "     --log-level <level>   Set the log level",
            " -S, --show-error          Show error even when -s is used",
            " -s, --silent              Silent mode",
            "     --trace <file>        Write a debug trace to <file>",
            "     --trace-ascii <file>  Like --trace, but without hex",
            "     --trace-time          Add time stamps to log lines",
            " -v, --verbose             Log every exchange event",
            " -w, --write-out <format>  Print <format> after each exchange");

    [TestMethod]
    [DataRow("--silent", DisplayName = "Long name")]
    [DataRow("-s", DisplayName = "Short name")]
    [DataRow("--no-silent", DisplayName = "Negated")]
    public void Answer_Silent_IsItsPage(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "    -s, --silent",
            "        Silent mode. Default: off.",
            "",
            "        Categories: logging.",
            "");

    [TestMethod]
    [DataRow("--show-error", DisplayName = "Long name")]
    [DataRow("-S", DisplayName = "Short name, upper case")]
    [DataRow("--no-show-error", DisplayName = "Negated")]
    public void Answer_ShowError_IsItsPage(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "    -S, --show-error",
            "        Show error even when -s is used. Default: off.",
            "",
            "        Categories: logging.",
            "");

    [TestMethod]
    [DataRow("--log-level", "    --log-level <level>", "Set the log level. Default: info.")]
    [DataRow("--trace", "    --trace <file>", "Write a debug trace to <file>. Default: none.")]
    [DataRow("--trace-ascii", "    --trace-ascii <file>", "Like --trace, but without hex. Default: none.")]
    [DataRow("--trace-time", "    --trace-time", "Add time stamps to log lines. Default: off.")]
    [DataRow("--no-trace-time", "    --trace-time", "Add time stamps to log lines. Default: off.")]
    [DataRow("--log-file", "    --log-file <file>", "Append the log to <file>. Default: stderr.")]
    public void Answer_LoggingOption_IsItsPage(string subject, string leftSide, string description) =>
        AssertOutput(
            HelpText.Answer(subject),
            leftSide,
            "        " + description,
            "",
            "        Categories: logging.",
            "");

    [TestMethod]
    [DataRow("--user", DisplayName = "Long name")]
    [DataRow("-u", DisplayName = "Short name")]
    public void Answer_User_IsItsPage(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "    -u, --user <user:password>",
            "        Add an account (repeatable). Default: no accounts.",
            "",
            "        Categories: amqp, amqp1, auth, azure-storage, coap, dns, ftp, grpc, gs,",
            "        http, imap, kafka, ldap, mcp, memcached, mqtt, mqtt5, nats, oci, pop3,",
            "        redis, rtsp, s3, signalr, smb, smtp, socketio, ssh, stomp, websocket,",
            "        webtransport, xmpp.",
            "");

    [TestMethod]
    public void Answer_UserFile_IsItsPage() =>
        AssertOutput(
            HelpText.Answer("--user-file"),
            "    --user-file <file>",
            "        Read accounts from a file. Default: none.",
            "",
            "        Categories: amqp, amqp1, auth, azure-storage, coap, dns, ftp, grpc, gs,",
            "        http, imap, kafka, ldap, mcp, memcached, mqtt, mqtt5, nats, oci, pop3,",
            "        redis, rtsp, s3, signalr, smb, smtp, socketio, ssh, stomp, websocket,",
            "        webtransport, xmpp.",
            "");

    [TestMethod]
    public void Answer_AllowAnonymous_IsItsPageWithItsExplanation() =>
        AssertOutput(
            HelpText.Answer("--allow-anonymous"),
            [
                "    --allow-anonymous",
                "        Accept most logins or none (warns). Default: off.",
                "",
                .. AllowAnonymousExplanationLines,
                "",
                "        Categories: amqp, amqp1, auth, azure-storage, coap, dns, ftp, grpc, gs,",
                "        http, imap, kafka, ldap, mcp, memcached, mqtt, mqtt5, nats, oci, pop3,",
                "        proxy, redis, rtsp, s3, security, signalr, smb, smtp, socketio, socks,",
                "        ssh, stomp, syslog, testing, websocket, webtransport, xmpp.",
                "",
            ]);

    [TestMethod]
    [DataRow("--allow-plaintext-auth", DisplayName = "Long name")]
    [DataRow("--no-allow-plaintext-auth", DisplayName = "Negated")]
    public void Answer_AllowPlaintextAuth_IsItsPageWithItsExplanation(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            [
                "    --allow-plaintext-auth",
                "        Accept passwords in clear (warns). Default: off.",
                "",
                .. AllowPlaintextAuthExplanationLines,
                "",
                "        Categories: amqp, amqp1, auth, azure-storage, ftp, grpc, gs, http,",
                "        imap, kafka, ldap, mcp, memcached, mqtt, mqtt5, nats, oci, pop3, proxy,",
                "        redis, rtsp, security, signalr, smtp, socketio, socks, stomp, testing,",
                "        websocket, xmpp.",
                "",
            ]);

    [TestMethod]
    public void Answer_SelfSigned_IsItsPageWithItsExplanation() =>
        AssertOutput(
            HelpText.Answer("--self-signed"),
            [
                "    --self-signed",
                "        Throwaway certificate (warns). Default: off.",
                "",
                .. SelfSignedExplanationLines,
                "",
                "        Categories: ldap, security, smb, testing, tls.",
                "",
            ]);

    [TestMethod]
    public void Answer_Auth_IsItsPageWithItsDefaultWrappedAndItsExplanation() =>
        AssertOutput(
            HelpText.Answer("--auth"),
            [
                "    --auth <methods>",
                "        Authentication methods accepted. Default: digest,cram-md5,basic,plain,",
                "        login,bearer,oauthbearer,xoauth2,external,aws-sigv4.",
                "",
                .. AuthExplanationLines,
                "",
                "        Categories: amqp, amqp1, auth, dns, grpc, gs, http, imap, kafka, ldap,",
                "        mcp, mqtt5, pop3, rtsp, security, signalr, smb, smtp, testing,",
                "        websocket, webtransport, xmpp.",
                "",
            ]);

    [TestMethod]
    [DataRow("amqp", DisplayName = "AMQP 0-9-1")]
    [DataRow("amqp1", DisplayName = "AMQP 1.0")]
    public void Answer_AmqpCategory_ListsAuth(string category) =>
        StringAssert.Contains(HelpText.Answer(category).Output, "--auth <methods>");

    // The AMQP 1.0 container reads --max-filesize as its links' max-message-size and as the bound on the
    // bytes held in transactions (BL-2046).
    [TestMethod]
    public void Answer_Amqp1_ListsMaxFilesizeOnItsHelpAndAiHelpPages()
    {
        StringAssert.Contains(HelpText.Answer("amqp1").Output, "--max-filesize <bytes>");
        StringAssert.Contains(AiHelpText.Answer("amqp1").Output, "| `--max-filesize <bytes>` |");
    }

    [TestMethod]
    [DataRow("--manual", DisplayName = "Long name")]
    [DataRow("-M", DisplayName = "Short name")]
    public void Answer_Manual_IsItsPage(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "    -M, --manual",
            "        Display the full manual.",
            "",
            "        Categories: surl.",
            "");

    [TestMethod]
    [DataRow("--no-user")]
    [DataRow("--no-user-file")]
    [DataRow("--no-auth")]
    [DataRow("--no-log-level")]
    [DataRow("--no-trace")]
    [DataRow("--no-trace-ascii")]
    [DataRow("--no-log-file")]
    public void Answer_NegatedOptionThatIsNotNegatable_IsTheIncorrectOptionAnswer(string subject) =>
        Assert.AreEqual(HelpText.Answer("--nosuch"), HelpText.Answer(subject));

    [TestMethod]
    public void Answer_Mqtt_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("mqtt"),
            "mqtt: MQTT and MQTTS protocol",
            Row(40, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(40, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(40, "    --directory <directory>", "Data directory, else in memory"),
            Row(40, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(40, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(40, "    --max-message <bytes>", "Largest framed message accepted"),
            Row(40, "    --mqtt-hold-subscription <count>", "Hold a subscribe open for live publishes"),
            Row(40, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(40, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Ftp_ListsEveryOptionTheFtpServerReads() =>
        AssertOutput(
            HelpText.Answer("ftp"),
            "ftp: FTP and FTPS protocol",
            Row(32, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(32, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(32, "    --allow-uploads", "Accept uploads into served files"),
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --list-directories", "Answer directory listings"),
            Row(32, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(32, "    --max-line <bytes>", "Longest command line accepted"),
            Row(32, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(32, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(32, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Imap_ListsEveryOptionTheImapServerReads() =>
        AssertOutput(
            HelpText.Answer("imap"),
            "imap: IMAP and IMAPS protocol",
            Row(32, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(32, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(32, "    --auth <methods>", "Authentication methods accepted"),
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(32, "    --max-line <bytes>", "Longest command line accepted"),
            Row(32, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(32, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Pop3_ListsEveryOptionThePop3ServerReads() =>
        AssertOutput(
            HelpText.Answer("pop3"),
            "pop3: POP3 and POP3S protocol",
            Row(32, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(32, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(32, "    --auth <methods>", "Authentication methods accepted"),
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --max-line <bytes>", "Longest command line accepted"),
            Row(32, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(32, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Rtsp_ListsEveryOptionTheRtspServerReads() =>
        AssertOutput(
            HelpText.Answer("rtsp"),
            "rtsp: RTSP protocol",
            Row(34, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(34, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(34, "    --allow-uploads", "Accept uploads into served files"),
            Row(34, "    --auth <methods>", "Authentication methods accepted"),
            Row(34, "    --directory <directory>", "Data directory, else in memory"),
            Row(34, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(34, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(34, "    --max-request-head <bytes>", "Largest HTTP or RTSP request head"),
            Row(34, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(34, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Ldap_ListsEveryOptionTheLdapServerReads() =>
        AssertOutput(
            HelpText.Answer("ldap"),
            "ldap: LDAP protocol",
            Row(32, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(32, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(32, "    --auth <methods>", "Authentication methods accepted"),
            Row(32, "    --cacert <file>", "CA certificates for client certs"),
            Row(32, "    --cert <file>", "Server certificate file"),
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --key <file>", "Private key for --cert"),
            Row(32, "    --keytab <file>", "Read Kerberos service keys from a keytab file"),
            Row(32, "    --max-message <bytes>", "Largest framed message accepted"),
            Row(32, "    --self-signed", "Throwaway certificate (warns)"),
            Row(32, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(32, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Smb_ListsEveryOptionTheSmbServerReads() =>
        AssertOutput(
            HelpText.Answer("smb"),
            "smb: SMB and SMBS protocol",
            Row(32, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(32, "    --allow-uploads", "Accept uploads into served files"),
            Row(32, "    --auth <methods>", "Authentication methods accepted"),
            Row(32, "    --cert <file>", "Server certificate file"),
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --key <file>", "Private key for --cert"),
            Row(32, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(32, "    --max-message <bytes>", "Largest framed message accepted"),
            Row(32, "    --self-signed", "Throwaway certificate (warns)"),
            Row(32, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(32, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(32, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Smtp_ListsEveryOptionTheSmtpServerReads() =>
        AssertOutput(
            HelpText.Answer("smtp"),
            "smtp: SMTP and SMTPS protocol",
            Row(32, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(32, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(32, "    --auth <methods>", "Authentication methods accepted"),
            Row(32, "    --directory <directory>", "Data directory, else in memory"),
            Row(32, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(32, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(32, "    --max-line <bytes>", "Longest command line accepted"),
            Row(32, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(32, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Ssh_ListsEveryOptionTheSshServerReads() =>
        AssertOutput(
            HelpText.Answer("ssh"),
            "ssh: SSH protocol",
            Row(43, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(43, "    --allow-peer-links", "Let a peer make links"),
            Row(43, "    --allow-tcp-forwarding", "Allow SSH TCP forwarding (warns)"),
            Row(43, "    --allow-uploads", "Accept uploads into served files"),
            Row(43, "    --allow-weak-ssh-algorithms", "Offer weak SSH algorithms (warns)"),
            Row(43, "    --authorized-keys <user:file>", "SSH public keys a user may use"),
            Row(43, "    --directory <directory>", "Data directory, else in memory"),
            Row(43, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(43, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(43, "    --hostcert <file>", "SSH host certificate file"),
            Row(43, "    --hostkey <file>", "SSH host private key file"),
            Row(43, "    --list-directories", "Answer directory listings"),
            Row(43, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(43, "    --max-message <bytes>", "Largest framed message accepted"),
            Row(43, "    --pass <phrase>", "Passphrase for --key and --hostkey"),
            Row(43, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(43, "    --ssh-ciphers <names>", "Offer only these SSH ciphers"),
            Row(43, "    --ssh-macs <names>", "Offer only these SSH MACs"),
            Row(43, "    --tcp-forwarding-destination <dest>", "Widen SSH forwarding destinations"),
            Row(43, "    --throwaway-hostkey", "Throwaway SSH host key (warns)"),
            Row(43, "-u, --user <user:password>", "Add an account (repeatable)"),
            Row(43, "    --user-file <file>", "Read accounts from a file"));

    [TestMethod]
    public void Answer_Security_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("security"),
            "security: Options that widen what a peer may do",
            Row(43, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(43, "    --allow-peer-links", "Let a peer make links"),
            Row(43, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(43, "    --allow-tcp-forwarding", "Allow SSH TCP forwarding (warns)"),
            Row(43, "    --allow-uploads", "Accept uploads into served files"),
            Row(43, "    --allow-weak-ssh-algorithms", "Offer weak SSH algorithms (warns)"),
            Row(42, "    --allow-zone-transfer", "Answer DNS zone transfers (AXFR, IXFR)"),
            Row(43, "    --auth <methods>", "Authentication methods accepted"),
            Row(43, "    --az-plaintext", "Serve az as plain HTTP (warns)"),
            Row(43, "    --control <listen URL>", "Serve the test control endpoint"),
            Row(43, "    --control-token-file <file>", "Bearer token file for --control"),
            Row(43, "    --dpop-seed <n>", "Repeatable DPoP nonces (warns)"),
            Row(43, "    --fault <kind>[;<key>=<value>]", "Misbehave on purpose (repeatable)"),
            Row(43, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(43, "    --gs-plaintext", "Serve gs as plain HTTP (warns)"),
            Row(43, "    --haproxy-protocol", "Trust PROXY protocol headers (warns)"),
            Row(43, "    --list-directories", "Answer directory listings"),
            Row(43, "    --masque-address <address>", "MASQUE proxy's own tunnel address"),
            Row(43, "    --masque-client-address <address>", "Address a MASQUE client is assigned"),
            Row(43, "    --oauth2-allow-http", "Serve OAuth 2.0 on plain http (warns)"),
            Row(43, "    --oauth2-allow-plain-pkce", "Accept the plain PKCE method (warns)"),
            Row(43, "    --oauth2-seed <n>", "Repeatable OAuth 2.0 tokens (warns)"),
            Row(43, "    --oci-plaintext", "Serve oci as plain HTTP (warns)"),
            Row(43, "    --odoh-proxy-insecure", "Trust any Oblivious DoH cert (warns)"),
            Row(43, "    --odoh-seed <n>", "Repeatable Oblivious DoH key (warns)"),
            Row(43, "    --ohttp-relay-insecure", "Trust any OHTTP gateway cert (warns)"),
            Row(43, "    --ohttp-seed <n>", "Repeatable OHTTP gateway key (warns)"),
            Row(43, "    --privacy-pass-seed <n>", "Repeatable Privacy Pass key (warns)"),
            Row(43, "    --proxy-allow-origin <address>", "Let the proxy reach more origins"),
            Row(43, "    --s3-plaintext", "Serve s3 as plain HTTP (warns)"),
            Row(43, "    --self-signed", "Throwaway certificate (warns)"),
            Row(43, "    --serve-dot-files", "Serve names that start with a dot"),
            Row(43, "    --tcp-forwarding-destination <dest>", "Widen SSH forwarding destinations"),
            Row(43, "    --throwaway-ech-key <public-name>", "Throwaway ECH key for a name"),
            Row(43, "    --throwaway-hostkey", "Throwaway SSH host key (warns)"),
            Row(43, "    --tlsv1.0", "Accept TLS 1.0 or later"),
            Row(43, "    --tlsv1.1", "Accept TLS 1.1 or later"),
            Row(43, "    --vm-socket <endpoint>", "Listen on a Hyper-V socket or vsock"),
            Row(43, "    --webdav", "Answer WebDAV requests (warns)"),
            Row(43, "    --wireguard-accept-any-peer", "Accept any WireGuard client (warns)"),
            Row(43, "    --wireguard-seed <n>", "Repeatable WireGuard keys (warns)"));

    [TestMethod]
    public void Answer_Surl_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("surl"),
            "surl: The command line tool itself",
            Row(37, "    --abstract-unix-socket <name>", "Listen on an abstract socket (Linux)"),
            Row(37, "    --aihelp <topic>", "Markdown help for AI agents"),
            Row(37, "-K, --config <file>", "Read options from a file (repeatable)"),
            Row(37, "-h, --help <subject>", "Get help for commands"),
            Row(37, "-M, --manual", "Display the full manual"),
            Row(37, "    --named-pipe <name>", "Listen on a Windows named pipe"),
            Row(37, "    --unix-socket <path>", "Listen on a Unix domain socket file"),
            Row(37, "    --url <listen URL>", "Add a listen URL (repeatable)"),
            Row(37, "-V, --version", "Show version number and quit"),
            Row(37, "    --vm-socket <endpoint>", "Listen on a Hyper-V socket or vsock"));

    [TestMethod]
    public void Answer_Telnet_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("telnet"),
            "telnet: TELNET protocol",
            "     --max-line <bytes>  Longest command line accepted");

    // The SOCKS server reads the proxy accounts, the --keytab, the --proxy-allow-origin ranges and the
    // --head-timeout, and never --proxy-auth (BL-1915, BL-1920).
    [TestMethod]
    public void Answer_Socks_ListsItsOptionsButNotProxyAuth() =>
        AssertOutput(
            HelpText.Answer("socks"),
            "socks: SOCKS4, SOCKS4a, SOCKS5 and SOCKS5h proxy protocol",
            Row(38, "    --allow-anonymous", "Accept most logins or none (warns)"),
            Row(38, "    --allow-plaintext-auth", "Accept passwords in clear (warns)"),
            Row(38, "    --head-timeout <seconds>", "Time to send a request head"),
            Row(35, "    --keytab <file>", "Read Kerberos service keys from a keytab file"),
            Row(38, "    --proxy-allow-origin <address>", "Let the proxy reach more origins"),
            Row(38, "-U, --proxy-user <user:password>", "Add a proxy account (repeatable)"),
            Row(38, "    --proxy-user-file <file>", "Read proxy accounts from a file"));

    [TestMethod]
    public void Answer_AiHelpSocks_ListsItsOptionsButNotProxyAuth()
    {
        var optionRows = AiHelpText.Answer("socks").Output.ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.StartsWith("| `-", StringComparison.Ordinal))
            .Select(line => line.Split('`')[1]);

        CollectionAssert.AreEqual(
            new[]
            {
                "--allow-anonymous",
                "--allow-plaintext-auth",
                "--head-timeout <seconds>",
                "--keytab <file>",
                "--proxy-allow-origin <address>",
                "-U, --proxy-user <user:password>",
                "--proxy-user-file <file>",
            },
            optionRows.ToArray());
    }

    [TestMethod]
    public void Answer_Tftp_ListsItsOptions() =>
        AssertOutput(
            HelpText.Answer("tftp"),
            "tftp: TFTP protocol",
            Row(31, "    --allow-uploads", "Accept uploads into served files"),
            Row(31, "    --directory <directory>", "Data directory, else in memory"),
            Row(31, "    --follow-symlinks", "Follow links that stay in the root"),
            Row(31, "    --max-filesize <bytes>", "Largest upload accepted"),
            Row(31, "    --serve-dot-files", "Serve names that start with a dot"));

    [TestMethod]
    [DataRow("tls")]
    [DataRow("TLS", DisplayName = "Any case")]
    public void Answer_Tls_ListsItsOptions(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "tls: TLS certificates and versions",
            "     --cacert <file>                    CA certificates for client certs",
            "     --cert <file>                      Server certificate file",
            "     --cert-type <type>                 Format of --cert: PEM, DER or P12",
            "     --dns-transport <list>             DNS transports to serve",
            "     --ech-key <file>                   ECH key file, RFC 9934 (repeatable)",
            "     --key <file>                       Private key for --cert",
            "     --key-type <type>                  Format of --key: PEM or DER",
            "     --pass <phrase>                    Passphrase for --key and --hostkey",
            "     --self-signed                      Throwaway certificate (warns)",
            "     --srp-groups <file>                TLS-SRP groups, GnuTLS tpasswd.conf",
            "     --srp-verifiers <file>             TLS-SRP accounts, GnuTLS tpasswd file",
            "     --throwaway-ech-key <public-name>  Throwaway ECH key for a name",
            "     --tls-max <version>                Highest TLS version accepted",
            "     --tlsauthtype <type>               Serve TLS-SRP: SRP is the only type",
            "     --tlspassword <password>           TLS-SRP password (needs --tlsuser)",
            "     --tlsuser <name>                   TLS-SRP user name (needs --tlspassword)",
            "     --tlsv1.0                          Accept TLS 1.0 or later",
            "     --tlsv1.1                          Accept TLS 1.1 or later",
            "     --tlsv1.2                          Accept TLS 1.2 or later (default)",
            "     --tlsv1.3                          Accept TLS 1.3 or later");

    // The account and authentication options of each server topic (BL-1902).

    private static readonly (string Name, string LeftSide, string Description)[] AccountAndAuthenticationOptions =
    [
        ("user", "-u, --user <user:password>", "Add an account (repeatable)"),
        ("user-file", "--user-file <file>", "Read accounts from a file"),
        ("allow-anonymous", "--allow-anonymous", "Accept most logins or none (warns)"),
        ("allow-plaintext-auth", "--allow-plaintext-auth", "Accept passwords in clear (warns)"),
        ("auth", "--auth <methods>", "Authentication methods accepted"),
    ];

    private const string AllFive = "user user-file allow-anonymous allow-plaintext-auth auth";
    private const string AccountsAndBothLoosenings = "user user-file allow-anonymous allow-plaintext-auth";
    private const string AccountsAnonymousAndAuth = "user user-file allow-anonymous auth";
    private const string AccountsAndAnonymous = "user user-file allow-anonymous";
    private const string BothLoosenings = "allow-anonymous allow-plaintext-auth";

    // Every server topic - each help category with schemes, and proxy - with the options its server reads.
    private static readonly Dictionary<string, string> OptionsEachServerReads = new()
    {
        ["amqp"] = AllFive,
        ["amqp1"] = AllFive,
        ["azure-storage"] = AccountsAndBothLoosenings,
        ["coap"] = AccountsAndAnonymous,
        ["dict"] = "",
        // DNS over HTTPS alone logs in, and it is always TLS.
        ["dns"] = AccountsAnonymousAndAuth,
        ["ftp"] = AccountsAndBothLoosenings,
        ["gopher"] = "",
        ["grpc"] = AllFive,
        // --auth decides whether a bearer token is accepted.
        ["gs"] = AllFive,
        ["http"] = AllFive,
        ["imap"] = AllFive,
        ["kafka"] = AllFive,
        ["ldap"] = AllFive,
        // MASQUE judges the proxy accounts (-U) only, never --user or --auth, as the proxy and SOCKS do.
        ["masque"] = "",
        // WireGuard has no login: a client is known by its public key (--wireguard-peer), never by --user or --auth.
        ["wireguard"] = "",
        ["mcp"] = AllFive,
        ["memcached"] = AccountsAndBothLoosenings,
        ["mqtt"] = AccountsAndBothLoosenings,
        ["mqtt5"] = AllFive,
        ["nats"] = AccountsAndBothLoosenings,
        ["oci"] = AccountsAndBothLoosenings,
        ["pop3"] = AllFive,
        // The proxy and SOCKS listeners log in the -U accounts, never --user or --auth.
        ["proxy"] = BothLoosenings,
        ["redis"] = AccountsAndBothLoosenings,
        ["rtsp"] = AllFive,
        ["s3"] = AccountsAndAnonymous,
        ["signalr"] = AllFive,
        ["smb"] = AccountsAnonymousAndAuth,
        ["smtp"] = AllFive,
        ["socketio"] = AccountsAndBothLoosenings,
        ["socks"] = BothLoosenings,
        ["ssh"] = AccountsAndAnonymous,
        ["stomp"] = AccountsAndBothLoosenings,
        // Nothing in syslog logs in: the one option is who may send without an identity.
        ["syslog"] = "allow-anonymous",
        ["telnet"] = "",
        ["tftp"] = "",
        ["websocket"] = AllFive,
        // WebTransport is HTTP/3, so always TLS.
        ["webtransport"] = AccountsAnonymousAndAuth,
        ["xmpp"] = AllFive,
    };

    [TestMethod]
    public void Answer_EveryServerTopic_ListsExactlyTheAccountAndAuthenticationOptionsItsServerReads()
    {
        foreach (var (topic, expected) in OptionsEachServerReads)
        {
            var helpLines = HelpText.Answer(topic).Output.ReplaceLineEndings("\n").Split('\n');
            var aiHelp = AiHelpText.Answer(topic).Output;

            var inHelp = AccountAndAuthenticationOptions
                .Where(option => helpLines.Any(line => line.EndsWith(" " + option.Description, StringComparison.Ordinal)))
                .Select(option => option.Name);
            var inAiHelp = AccountAndAuthenticationOptions
                .Where(option => aiHelp.Contains($"| `{option.LeftSide}` |", StringComparison.Ordinal))
                .Select(option => option.Name);

            Assert.AreEqual(expected, string.Join(' ', inHelp), $"--help {topic}");
            Assert.AreEqual(expected, string.Join(' ', inAiHelp), $"--aihelp {topic}");
        }
    }

    [TestMethod]
    public void Answer_EveryServerTopic_HasItsAccountAndAuthenticationOptionsPinned() =>
        CollectionAssert.AreEquivalent(
            HelpCategories.All.Where(category => category.Schemes.Count > 0 || category.Name == "proxy").Select(category => category.Name).ToArray(),
            OptionsEachServerReads.Keys.ToArray());

    // --help <option>.

    [TestMethod]
    public void Answer_LongOption_IsItsPageWithItsDefaultAndCategories() =>
        AssertOutput(
            HelpText.Answer("--max-line"),
            "    --max-line <bytes>",
            "        Longest command line accepted. Default: 8192.",
            "",
            "        Categories: dict, ftp, gopher, imap, limits, nats, pop3, smtp, stomp,",
            "        telnet.",
            "");

    [TestMethod]
    [DataRow("-h", DisplayName = "Short name")]
    [DataRow("--help", DisplayName = "Long name")]
    public void Answer_OptionWithNoDefault_IsItsPageWithoutADefault(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "    -h, --help <subject>",
            "        Get help for commands.",
            "",
            "        Categories: surl.",
            "");

    [TestMethod]
    public void Answer_AiHelp_IsItsPageWithoutADefault() =>
        AssertOutput(
            HelpText.Answer("--aihelp"),
            "    --aihelp <topic>",
            "        Markdown help for AI agents.",
            "",
            "        Categories: surl.",
            "");

    [TestMethod]
    [DataRow("--no-verbose", DisplayName = "Negated")]
    [DataRow("-v", DisplayName = "Short name")]
    public void Answer_NegatedOrShortOption_IsThatOptionsPage(string subject) =>
        AssertOutput(
            HelpText.Answer(subject),
            "    -v, --verbose",
            "        Log every exchange event. Default: off.",
            "",
            "        Categories: logging.",
            "");

    [TestMethod]
    public void Answer_Key_IsItsPageWithItsLongDefault() =>
        AssertOutput(
            HelpText.Answer("--key"),
            "    --key <file>",
            "        Private key for --cert. Default: the key in the --cert file.",
            "",
            "        Categories: ldap, smb, tls.",
            "");

    [TestMethod]
    [DataRow("--nosuch")]
    [DataRow("--")]
    [DataRow("-")]
    [DataRow("-sv", DisplayName = "A bundle")]
    [DataRow("-X", DisplayName = "An unknown short name")]
    [DataRow("--max-time=x", DisplayName = "With a value")]
    [DataRow("--no-tlsv1.2", DisplayName = "Negating an option that cannot be negated")]
    [DataRow("--no-nosuch", DisplayName = "Negating an unknown option")]
    [DataRow("--HELP", DisplayName = "Long names match in their own case only")]
    public void Answer_OptionSubjectNamingNoOption_WritesTheIncorrectOptionLineToStderrOnly(string subject)
    {
        var answer = HelpText.Answer(subject);

        Assert.AreEqual(string.Empty, answer.Output);
        Assert.AreEqual("surl: Incorrect option name to show help for, see surl -h" + NewLine, answer.Error);
    }

    // Every option and every line.

    [TestMethod]
    public void Answer_EveryOption_AppearsInAllAndInAtLeastOneCategory()
    {
        var allLines = Lines(HelpText.Answer("all"));
        var categoryPages = HelpCategories.All.Select(category => Lines(HelpText.Answer(category.Name))).ToArray();

        Assert.HasCount(CommandLineOptions.All.Count, allLines);
        foreach (var option in CommandLineOptions.All)
        {
            var marker = $"--{option.LongName}";
            Assert.IsTrue(allLines.Any(line => ContainsOption(line, marker)), option.LongName);
            Assert.IsTrue(categoryPages.Any(page => page.Skip(1).Any(line => ContainsOption(line, marker))), option.LongName);
            Assert.IsTrue(option.Help.Categories.All(name => HelpCategories.TryFind(name, out _)), option.LongName);
        }
    }

    [TestMethod]
    public void Answer_Testing_ExplainsEveryLooseningOptionAndNamesOnlyOptionsThatExist()
    {
        var text = HelpText.Answer("testing").Output;

        foreach (var looseningOption in new[] { "--allow-anonymous", "--allow-plaintext-auth", "--auth <methods>", "--az-plaintext", "--gs-plaintext", "--oci-plaintext", "--s3-plaintext", "--self-signed", "--throwaway-ech-key <public-name>", "--throwaway-hostkey" })
        {
            StringAssert.Contains(text, NewLine + "    " + looseningOption + NewLine, looseningOption);
        }

        OptionNames.AssertEveryNamedOptionExists(text);
    }

    [TestMethod]
    public void Answer_EveryPage_HasNoTrailingSpaceAndNoLinePast79Columns()
    {
        string?[] subjects =
        [
            null, "all", "category", "nosuch",
            .. HelpCategories.All.Select(category => category.Name),
            .. CommandLineOptions.All.Select(option => "--" + option.LongName),
        ];

        foreach (var subject in subjects)
        {
            foreach (var line in Lines(HelpText.Answer(subject)))
            {
                Assert.AreEqual(line.TrimEnd(), line, subject);
                Assert.IsLessThanOrEqualTo(79, line.Length, subject);
            }
        }
    }

    private static bool ContainsOption(string line, string marker) =>
        line.Contains(marker + " ", StringComparison.Ordinal);

    private static string[] Lines(HelpAnswer answer) =>
        answer.Output.Split(NewLine)[..^1];

    /// <summary>An option line whose description starts in <paramref name="column"/> (1-based).</summary>
    private static string Row(int column, string leftSide, string description) =>
        " " + leftSide.PadRight(column - 4) + "  " + description;

    private static void AssertOutput(HelpAnswer answer, params string[] lines)
    {
        Assert.AreEqual(string.Concat(lines.Select(line => line + NewLine)), answer.Output);
        Assert.AreEqual(string.Empty, answer.Error);
    }
}
