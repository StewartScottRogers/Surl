namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] ListenUrlsSectionLines =>
    [
        "LISTEN URLS",
        "",
        "    A listen URL is scheme://host[:port][/]. The host is an IPv4 address, an",
        "    IPv6 address in brackets, or a host name; 0.0.0.0 and [::] listen on every",
        "    interface, and nothing else does. Without a port the scheme's default port",
        "    is used, and port 0 asks for an ephemeral port. A listen URL has no user",
        "    name, password, path, query or fragment.",
        "",
        "    Once every listener has bound, surl writes one line per listen URL to",
        "    stdout, in command-line order:",
        "",
        "        Listening on <scheme>://<host>:<bound port>/",
        "",
        "    The line shows the port each listener got, so a test that asked for port 0",
        "    reads its port from it. Several listen URLs are several listeners. tftp,",
        "    coap, coaps, webtransport and wireguard listen on UDP only. dns, syslog,",
        "    masque, and https with --http3, listen on UDP and TCP; --dns-transport",
        "    and --syslog-transport change that for dns and syslog. mcp+stdio listens",
        "    on no port: it serves standard input and output. The other schemes listen",
        "    on TCP.",
        "",
        "    --unix-socket <path> listens on a Unix domain socket file instead of a",
        "    TCP port, as curl --unix-socket <path> connects to one; on Linux,",
        "    --abstract-unix-socket <name> listens on an abstract socket name. The",
        "    last of the two given wins. Exactly one listen URL is then allowed, and",
        "    its host and port are only what the server expects in requests:",
        "",
        "        surl --unix-socket /tmp/surl.sock http://localhost/",
        "        Listening on http://localhost:80/ over unix:///tmp/surl.sock",
        "",
        "    A second listen URL, --http3 and a scheme that listens on UDP are",
        "    refused, exit 2: tftp, coap, coaps, dns, masque, webtransport, wireguard,",
        "    and syslog unless --syslog-transport tcp keeps it off UDP. A path that",
        "    exists already, one longer than the platform allows, and an abstract",
        "    name off Linux exit 45. The file is made owner-only off Windows and",
        "    removed when surl stops.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheListenUrlsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(ListenUrlsSectionLines.Select(line => line + NewLine)));
}
