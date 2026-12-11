namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>listen-urls</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> ListenUrlsAbout =>
    [
        "A listen URL is `scheme://host[:port][/]`. The host is an IPv4 address, an IPv6 address in brackets, or a host name; `0.0.0.0` and `[::]` listen on every interface, and nothing else does. A listen URL has no user name, password, path, query or fragment; one that does, or is otherwise malformed, writes `surl: (3) URL rejected: <reason>` and exits 3.",
        "Without a port the scheme's default port is used (each protocol topic's Schemes section lists it), and port 0 asks for an ephemeral port.",
        "Once every listener has bound, surl writes one line per listen URL to stdout, in command-line order: `Listening on <scheme>://<host>:<bound port>/`. The line shows the port each listener got, so a test that asked for port 0 waits for the line and reads its port from the digits between the last `:` and the final `/`.",
        "Several listen URLs are several listeners, each with its own line. `tftp` listens on UDP and every other scheme on TCP.",
        "`--unix-socket <path>` listens on a Unix domain socket file instead of a TCP port, for `curl --unix-socket <path>`; on Linux `--abstract-unix-socket <name>` listens on an abstract socket name, and elsewhere it exits 45. The last of the two given wins. Exactly one listen URL is then allowed, and its host and port are only what the server expects in requests: `surl --unix-socket /tmp/surl.sock http://localhost/` writes `Listening on http://localhost:80/ over unix:///tmp/surl.sock`. A second listen URL, a scheme that listens on UDP (`tftp`, and the extended `coap`, `coaps` and `dns`), `--http3` are refused with `surl: option --unix-socket: <reason>` and exit 2. `ftp` and `ftps` serve their control connection on the socket and their data connections on loopback TCP (a passive reply names 127.0.0.1; an active `PORT` or `EPRT` may name any loopback address); upstream curl cannot open a passive data connection over `--unix-socket` (exit 6), so use `curl --unix-socket <path> -P 127.0.0.1`. A path that exists already, or is longer than the platform allows (107 bytes on Linux and Windows, 103 on macOS), exits 45; surl never deletes a file it did not make. The socket file is made owner-only (0600) off Windows and removed when surl stops.",
        "A scheme this build does not serve writes `surl: (1) Protocol \"<scheme>\" not supported` and exits 1, before any listener binds, as upstream curl's unsupported-protocol failure; `-s` without `-S` (or `--log-level none`) silences the line and leaves the exit code, and `surl --version` lists the schemes it serves.",
        "A listener that cannot bind writes `surl: (45) Could not bind <scheme>://<address>:<port>/: <reason>` and exits 45, and a host that resolves to nothing writes `surl: (6) Could not resolve host: <host>` and exits 6.",
        "surl serves until it is stopped with Ctrl+C or SIGTERM, and then exits 0.",
    ];
}
