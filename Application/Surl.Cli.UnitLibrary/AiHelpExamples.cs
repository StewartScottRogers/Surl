using Surl.Protocol.Abstractions;

namespace Surl.Cli;

/// <summary>
/// ADR-0046 decision 7's examples, in its order: each <c>surl</c> command line with every line it
/// writes, its exit code and the upstream curl 8.21.0 command line that reaches it.
/// </summary>
public static class AiHelpExamples
{
    /// <summary>The <see cref="AiHelpExample.Topic"/> of the overview's own example.</summary>
    public const string OverviewTopic = "overview";

    private const string HttpListenUrl = "http://127.0.0.1:0/";
    private const string ListeningOnHttp = "Listening on http://127.0.0.1:<port>/";

    private static readonly AiHelpExample[] Table =
    [
        Serving(OverviewTopic, "Serve HTTP on an ephemeral port", [HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/"]),
        Serving(
            "listen-urls",
            "Serve two listen URLs",
            [HttpListenUrl, "tftp://127.0.0.1:0/"],
            [ListeningOnHttp, "Listening on tftp://127.0.0.1:<port>/"],
            [],
            []),
        Refused("listen-urls", "A scheme this build does not serve", ["rtmp://127.0.0.1:0/"], ["surl: (1) Protocol \"rtmp\" not supported"], SurlExitCode.UnsupportedProtocol),
        Refused(
            "surl",
            "No listen URL",
            [],
            ["surl: " + CommandLineParser.NoUrlSpecified, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Serving("surl", "Read the listen URL from a config file", ["-K", "surl.cfg"], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/"])
            with { Precondition = AiHelpExamplePrecondition.ConfigFileExists },
        Serving(
            "surl",
            "Serve HTTP on a Unix domain socket file",
            ["--unix-socket", "surl.sock", "http://localhost/"],
            ["Listening on http://localhost:80/ over unix://surl.sock"],
            [],
            ["curl --unix-socket surl.sock http://localhost/"]),
        Serving("content", "Serve in memory, with listings", ["--list-directories", HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/"]),
        Serving("content", "Serve a data directory", ["--directory", "<path>", HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/<file>"])
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryExists },
        Serving("content", "Serve a folder as a read-only share", ["--share", "docs=<path>;readonly", HttpListenUrl], [ListeningOnHttp], [], ["curl http://127.0.0.1:<port>/docs/<file>"])
            with { Precondition = AiHelpExamplePrecondition.DirectoryExists },
        Refused(
            "content",
            "A data directory another surl holds",
            ["--directory", "<path>", HttpListenUrl],
            ["surl: (124) Directory <path> is in use by another surl process"],
            SurlExitCode.DataDirectoryInUse)
            with { Precondition = AiHelpExamplePrecondition.DataDirectoryHeldByAnotherSurl },
        Serving("auth", "Require a login", ["-u", "alice:secret", HttpListenUrl], [ListeningOnHttp], [], ["curl --digest -u alice:secret http://127.0.0.1:<port>/"]),
        Refused(
            "auth",
            "An LDAP account source over clear text",
            ["--user-ldap", "ldap://127.0.0.1:389/dc=example,dc=com;plaintext", HttpListenUrl],
            ["surl: (2) --user-ldap plaintext needs --allow-plaintext-auth"],
            SurlExitCode.FailedInit),
        Serving(
            "auth",
            "Read Kerberos service keys for Negotiate",
            ["--auth", "negotiate", "--keytab", "http.keytab", "--user-file", "users.txt", "http://0.0.0.0:8080/"],
            ["Listening on http://0.0.0.0:<port>/"],
            ["surl: warning: --auth: accepted methods are negotiate"],
            [])
            with { Precondition = AiHelpExamplePrecondition.KeytabAndUserFileExist },
        Serving(
            "mail",
            "Serve a mail domain's mailboxes from a CSV file",
            ["--mail-domain", "example.com", "--mailbox-file", "mailboxes.csv", "imap://127.0.0.1:0/"],
            ["Listening on imap://127.0.0.1:<port>/"],
            [],
            ["curl -u ann@example.com:secret imap://127.0.0.1:<port>/"])
            with { Precondition = AiHelpExamplePrecondition.MailboxFileExists },
        Serving(
            "mail",
            "Give a mailbox's folders their special uses",
            ["--mail-domain", "example.com", "--mailbox", "ann@example.com:pw;folders=Sent=sent,Drafts=drafts,Archive", "imap://127.0.0.1:0/"],
            ["Listening on imap://127.0.0.1:<port>/"],
            [],
            ["curl -u ann@example.com:pw imap://127.0.0.1:<port>/"]),
        Serving(
            "messages",
            "Retain everything published under a topic",
            ["--allow-anonymous", "--topic", "shop/#;retain", "mqtt://127.0.0.1:0/"],
            ["Listening on mqtt://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -d paid mqtt://127.0.0.1:<port>/shop/orders", "curl mqtt://127.0.0.1:<port>/shop/orders"]),
        Serving(
            "proxy",
            "Serve an HTTP proxy",
            ["--proxy", "http://127.0.0.1:0/"],
            ["Listening on http://127.0.0.1:<port>/"],
            [],
            ["curl -x http://127.0.0.1:<port>/ http://127.0.0.1:<origin-port>/"]),
        Serving(
            "proxy",
            "Ask the proxy's clients to log in",
            ["--proxy", "http://127.0.0.1:0/", "-U", "alice:secret"],
            ["Listening on http://127.0.0.1:<port>/"],
            [],
            ["curl -x http://127.0.0.1:<port>/ -U alice:secret http://127.0.0.1:<origin-port>/"]),
        Serving(
            "testing",
            "For a test: accept a password over plain HTTP",
            ["--allow-plaintext-auth", "-u", "alice:secret", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections"],
            ["curl -u alice:secret http://127.0.0.1:<port>/"]),
        Serving(
            "testing",
            "For a test: cut every download off after 4000000 bytes with a graceful close",
            ["--fault", "drop;after-bytes=4000000;close=graceful", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --fault: 1 fault rule(s) make this server misbehave on purpose"],
            ["curl -C - -O http://127.0.0.1:<port>/big.bin"]),
        Serving(
            "testing",
            "For a test: seed an account before any listener binds",
            ["--seed", "accounts:add_account;user_name=alice;password=secret", "--allow-plaintext-auth", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections"],
            ["curl --digest -u alice:secret http://127.0.0.1:<port>/"]),
        Refused(
            "testing",
            "A seed naming a store this instance does not hold",
            ["--seed", "nosuchstore:add", HttpListenUrl],
            ["surl: --seed nosuchstore:add: no store named 'nosuchstore' is held by this instance"],
            SurlExitCode.FailedInit),
        Serving(
            "tls",
            "For a test: serve HTTPS with a throwaway certificate",
            ["--self-signed", "https://127.0.0.1:0/"],
            ["Listening on https://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k https://127.0.0.1:<port>/"]),
        Serving(
            "tls",
            "Serve HTTPS over TLS-SRP with one account and no certificate",
            ["--tlsauthtype", "SRP", "--tlsuser", "jsmith", "--tlspassword", "abc", "https://127.0.0.1:0/"],
            ["Listening on https://127.0.0.1:<port>/"],
            [],
            ["curl -k --tlsauthtype SRP --tlsuser jsmith --tlspassword abc https://127.0.0.1:<port>/"]),
        Refused(
            "tls",
            "TLS-SRP with a user and no password",
            ["--tlsuser", "jsmith", "https://127.0.0.1:0/"],
            ["surl: option --tlsuser: needs --tlspassword", "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Refused(
            "tls",
            "A secure listen URL with no certificate",
            ["https://127.0.0.1:0/"],
            ["surl: (58) https://127.0.0.1:0/ needs a certificate: give --cert <file>, or --self-signed for a throwaway one"],
            SurlExitCode.CertificateProblem),
        Serving("logging", "Silent mode writes nothing", ["-s", HttpListenUrl], [], [], []),
        Refused(
            "limits",
            "An argument the option refuses",
            ["--max-time", "abc", HttpListenUrl],
            ["surl: option --max-time: " + OptionArgumentReader.NotANumber, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Serving(
            "amqp",
            "For a test: serve an AMQP 0-9-1 broker without accounts",
            ["--allow-anonymous", "amqp://127.0.0.1:0/"],
            ["Listening on amqp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "amqp1",
            "For a test: serve AMQP 1.0 without accounts",
            ["--allow-anonymous", "amqp1://127.0.0.1:0/"],
            ["Listening on amqp1://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "azure-storage",
            "For a test: serve Azure Blob Storage over HTTPS with a throwaway certificate",
            ["--self-signed", "-u", "devstoreaccount1:c2VjcmV0", "az://127.0.0.1:0/"],
            ["Listening on az://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Serving(
            "azure-storage",
            "For a test: serve Azure Blob Storage as plain HTTP for an http:// endpoint",
            ["--az-plaintext", "-u", "devstoreaccount1:c2VjcmV0", "az://127.0.0.1:0/"],
            ["Listening on az://127.0.0.1:<port>/"],
            ["surl: warning: --az-plaintext: az is served as plain HTTP, without TLS"],
            []),
        Serving("coap", "Serve CoAP",["coap://127.0.0.1:0/"], ["Listening on coap://127.0.0.1:<port>/"], [], []),
        Serving("dict", "Serve DICT", ["dict://127.0.0.1:0/"], ["Listening on dict://127.0.0.1:<port>/"], [], ["curl dict://127.0.0.1:<port>/d:surl"]),
        Serving("dns", "Serve DNS over UDP and TCP, zone transfers allowed", ["--allow-zone-transfer", "dns://127.0.0.1:0/"], ["Listening on dns://127.0.0.1:<port>/"], [], []),
        Serving(
            "ftp",
            "For a test: serve FTP without accounts",
            ["--allow-anonymous", "ftp://127.0.0.1:0/"],
            ["Listening on ftp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl ftp://127.0.0.1:<port>/example.txt"]),
        Serving("gopher", "Serve Gopher", ["gopher://127.0.0.1:0/"], ["Listening on gopher://127.0.0.1:<port>/"], [], ["curl gopher://127.0.0.1:<port>/"]),
        Serving(
            "grpc",
            "For a test: serve gRPC without accounts",
            ["--allow-anonymous", "grpc://127.0.0.1:0/"],
            ["Listening on grpc://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "gs",
            "For a test: serve Google Cloud Storage over HTTPS with a throwaway certificate and one account",
            ["--self-signed", "-u", "GOOGTESTKEY:secret", "gs://127.0.0.1:0/"],
            ["Listening on gs://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            []),
        Serving(
            "gs",
            "For a test: serve Google Cloud Storage, XML and JSON APIs, as plain HTTP for an http:// endpoint such as STORAGE_EMULATOR_HOST",
            ["--gs-plaintext", "-u", "GOOGTESTKEY:secret", "gs://127.0.0.1:0/"],
            ["Listening on gs://127.0.0.1:<port>/"],
            ["surl: warning: --gs-plaintext: gs is served as plain HTTP, without TLS"],
            []),
        Serving("http", "Serve HTTP", [HttpListenUrl], [ListeningOnHttp], [], ["curl -I http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: make every POST /orders answer 201",
            ["--allow-anonymous", "--seed", "routes:add_route;method=POST;path=/orders;status=201;body=created", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -d x http://127.0.0.1:<port>/orders"]),
        Serving(
            "http",
            "For a test: set a session cookie on every reply",
            ["--set-cookie", "session=t1;Path=/;HttpOnly", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -c jar.txt http://127.0.0.1:<port>/"]),
        Refused(
            "http",
            "HTTP/3 needs an https listen URL",
            ["--http3", HttpListenUrl],
            ["surl: option --http3: " + CommandLineParser.NeedsAnHttpsListenUrl, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
        Serving(
            "imap",
            "For a test: read mail without accounts",
            ["--allow-anonymous", "imap://127.0.0.1:0/"],
            ["Listening on imap://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl imap://127.0.0.1:<port>/"]),
        Serving(
            "kafka",
            "For a test: serve a Kafka broker without accounts",
            ["--allow-anonymous", "kafka://127.0.0.1:0/"],
            ["Listening on kafka://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "ldap",
            "For a test: accept a simple bind over plain LDAP",
            ["--allow-plaintext-auth", "-u", "alice:secret", "ldap://127.0.0.1:0/"],
            ["Listening on ldap://127.0.0.1:<port>/"],
            ["surl: warning: --allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections"],
            ["curl -u alice:secret ldap://127.0.0.1:<port>/"]),
        Serving(
            "mcp",
            "For a test: serve MCP without accounts",
            ["--allow-anonymous", "mcp://127.0.0.1:0/"],
            ["Listening on mcp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Refused(
            "mcp",
            "mcp+stdio: serves standard input and output alone",
            ["mcp+stdio:", "mcp://127.0.0.1:0/"],
            ["surl: mcp+stdio: serves standard input and output and cannot be combined with another listen URL"],
            SurlExitCode.FailedInit),
        Serving(
            "mqtt",
            "For a test: serve MQTT without accounts",
            ["--allow-anonymous", "mqtt://127.0.0.1:0/"],
            ["Listening on mqtt://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl mqtt://127.0.0.1:<port>/example"]),
        Serving(
            "mqtt5",
            "For a test: serve an MQTT 5.0 broker without accounts",
            ["--allow-anonymous", "mqtt5://127.0.0.1:0/"],
            ["Listening on mqtt5://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "nats",
            "For a test: serve NATS without accounts",
            ["--allow-anonymous", "nats://127.0.0.1:0/"],
            ["Listening on nats://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "oci",
            "For a test: serve an OCI registry over HTTPS with a throwaway certificate",
            ["--self-signed", "-u", "alice:secret", "oci://127.0.0.1:0/"],
            ["Listening on oci://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k -u alice:secret \"https://127.0.0.1:<port>/token?service=surl&scope=repository:<name>:pull\""]),
        Serving(
            "oci",
            "For a test: serve an OCI registry as plain HTTP for an http:// registry",
            ["--oci-plaintext", "--allow-anonymous", "oci://127.0.0.1:0/"],
            ["Listening on oci://127.0.0.1:<port>/"],
            [
                "surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)",
                "surl: warning: --oci-plaintext: oci is served as plain HTTP, without TLS",
            ],
            ["curl http://127.0.0.1:<port>/v2/"]),
        Serving(
            "pop3",
            "For a test: retrieve mail without accounts",
            ["--allow-anonymous", "pop3://127.0.0.1:0/"],
            ["Listening on pop3://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl pop3://127.0.0.1:<port>/"]),
        Serving(
            "redis",
            "For a test: serve Redis without accounts",
            ["--allow-anonymous", "redis://127.0.0.1:0/"],
            ["Listening on redis://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving("rtsp", "Serve RTSP", ["rtsp://127.0.0.1:0/"], ["Listening on rtsp://127.0.0.1:<port>/"], [], ["curl rtsp://127.0.0.1:<port>/"]),
        Serving(
            "s3",
            "For a test: serve S3 over HTTPS with a throwaway certificate",
            ["--self-signed", "-u", "AKIAIOSFODNN7EXAMPLE:secret", "s3://127.0.0.1:0/"],
            ["Listening on s3://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k --aws-sigv4 aws:amz:us-east-1:s3 -u AKIAIOSFODNN7EXAMPLE:secret https://127.0.0.1:<port>/<bucket>/<key>"]),
        Serving(
            "s3",
            "For a test: serve S3 as plain HTTP for an http:// endpoint",
            ["--s3-plaintext", "-u", "AKIAIOSFODNN7EXAMPLE:secret", "s3://127.0.0.1:0/"],
            ["Listening on s3://127.0.0.1:<port>/"],
            ["surl: warning: --s3-plaintext: s3 is served as plain HTTP, without TLS"],
            ["curl --aws-sigv4 aws:amz:us-east-1:s3 -u AKIAIOSFODNN7EXAMPLE:secret http://127.0.0.1:<port>/<bucket>/<key>"]),
        Serving(
            "smb",
            "Serve SMB shares to an NTLMv1 login",
            ["--auth", "ntlmv1", "-u", "alice:secret", "--directory", "<path>", "smb://127.0.0.1:0/"],
            ["Listening on smb://127.0.0.1:<port>/"],
            ["surl: warning: --auth: accepted methods are ntlmv1"],
            ["curl -u alice:secret smb://127.0.0.1:<port>/docs/readme.txt"]),
        Serving(
            "smtp",
            "For a test: receive mail without accounts",
            ["--allow-anonymous", "smtp://127.0.0.1:0/"],
            ["Listening on smtp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl --mail-from a@example.com --mail-rcpt b@example.com -T mail.txt smtp://127.0.0.1:<port>/example.com"]),
        Serving(
            "signalr",
            "For a test: serve a SignalR hub without accounts",
            ["--allow-anonymous", "signalr://127.0.0.1:0/"],
            ["Listening on signalr://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving(
            "socketio",
            "For a test: serve Socket.IO without accounts",
            ["--allow-anonymous", "socketio://127.0.0.1:0/"],
            ["Listening on socketio://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving("socks", "Serve SOCKS5", ["socks5://127.0.0.1:0/"], ["Listening on socks5://127.0.0.1:<port>/"], [], ["curl --socks5 127.0.0.1:<port> http://<origin>/"]),
        Serving(
            "socks",
            "Serve SOCKS5 on a Unix domain socket file",
            ["--unix-socket", "surl-socks.sock", "socks5h://localhost"],
            ["Listening on socks5h://localhost:1080/ over unix://surl-socks.sock"],
            [],
            ["curl --proxy socks5h://localhost/surl-socks.sock http://<origin>/"]),
        Refused(
            "ssh",
            "An SFTP listen URL with no host key",
            ["sftp://127.0.0.1:0/"],
            ["surl: (2) sftp://127.0.0.1:0/ needs a host key: give --hostkey <file>, or --throwaway-hostkey for a throwaway one"],
            SurlExitCode.FailedInit),
        Serving(
            "stomp",
            "For a test: serve a STOMP broker without accounts",
            ["--allow-anonymous", "stomp://127.0.0.1:0/"],
            ["Listening on stomp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Serving("telnet", "Serve TELNET", ["telnet://127.0.0.1:0/"], ["Listening on telnet://127.0.0.1:<port>/"], [], ["curl telnet://127.0.0.1:<port>/"]),
        Serving(
            "telnet",
            "For a test: script a banner, a prompt and a reply",
            ["--seed", "telnet:set_banner;text=Welcome to router", "--seed", "telnet:set_prompt;text=router> ", "--seed", "telnet:add_reply;line=show version;reply=version 1.2", "telnet://127.0.0.1:0/"],
            ["Listening on telnet://127.0.0.1:<port>/"],
            [],
            ["curl telnet://127.0.0.1:<port>/"]),
        Serving("tftp", "Serve TFTP", ["tftp://127.0.0.1:0/"], ["Listening on tftp://127.0.0.1:<port>/"], [], ["curl tftp://127.0.0.1:<port>/example.txt"]),
        Serving("websocket", "Serve WebSocket", ["ws://127.0.0.1:0/"], ["Listening on ws://127.0.0.1:<port>/"], [], ["curl ws://127.0.0.1:<port>/example.txt"]),
        Serving(
            "webtransport",
            "For a test: serve WebTransport with a throwaway certificate and no accounts",
            ["--self-signed", "--allow-anonymous", "webtransport://127.0.0.1:0/"],
            ["Listening on webtransport://127.0.0.1:<port>/"],
            [
                "surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)",
                "surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)",
            ],
            []),
        Serving("websocket", "Echo WebSocket messages", ["--ws-echo", "ws://127.0.0.1:0/"], ["Listening on ws://127.0.0.1:<port>/"], [], []),
        Serving("xmpp", "Serve XMPP", ["--allow-anonymous", "xmpp://127.0.0.1:0/"], ["Listening on xmpp://127.0.0.1:<port>/"], ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"], []),
        Serving(
            "xmpp",
            "For a test: seed a roster item and a message waiting for an offline account",
            ["--allow-anonymous", "--seed", "xmpp:add_roster_item;account=juliet@127.0.0.1;contact=romeo@127.0.0.1;name=Romeo;subscription=both", "--seed", "xmpp:add_offline_message;account=juliet@127.0.0.1;from=romeo@127.0.0.1;body=Wherefore art thou?", "xmpp://127.0.0.1:0/"],
            ["Listening on xmpp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
        Refused(
            "extended",
            "A scheme no server in this build answers",
            ["nosuchscheme://127.0.0.1:0/"],
            ["surl: (1) Protocol \"nosuchscheme\" not supported"],
            SurlExitCode.UnsupportedProtocol),
        Refused(
            "control",
            "A control endpoint that is not on loopback",
            ["--control", "http://0.0.0.0:0", "--control-token-file", "token.txt", HttpListenUrl],
            ["surl: (2) --control must listen on loopback (127.0.0.0/8, ::1 or localhost): http://0.0.0.0:0"],
            SurlExitCode.FailedInit),
    ];

    /// <summary>Every example, in ADR-0046 decision 7's order.</summary>
    public static IReadOnlyList<AiHelpExample> All => Table;

    private static AiHelpExample Serving(
        string topic, string title, string[] arguments, string[] output, string[] error, string[] curlCommandLines) =>
        new(topic, title, AiHelpExamplePrecondition.None, arguments, output, error, SurlExitCode.Ok, ServesUntilStopped: true, curlCommandLines);

    private static AiHelpExample Refused(string topic, string title, string[] arguments, string[] error, SurlExitCode exitCode) =>
        new(topic, title, AiHelpExamplePrecondition.None, arguments, [], error, exitCode, ServesUntilStopped: false, []);
}
