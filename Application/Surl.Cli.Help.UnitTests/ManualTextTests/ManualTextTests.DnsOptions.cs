namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] DnsOptionsSectionLines =>
    [
        "DNS OPTIONS",
        "",
        "    The extended DNS server answers dns listen URLs over UDP and TCP on the",
        "    same port, from the zone files <path>/.surl/dns/*.zone read once at",
        "    start; without --directory it holds no zone and answers REFUSED. Zone",
        "    transfers (AXFR, IXFR) are refused unless --allow-zone-transfer is",
        "    given. --dns-transport <list> (udp, tcp, tls, quic, https; default",
        "    udp,tcp) chooses the transports; tls is DNS over TLS (RFC 7858, ALPN dot),",
        "    quic is DNS over QUIC (RFC 9250, ALPN doq, UDP port 853) and https is",
        "    DNS over HTTPS (RFC 8484, /dns-query, port 443). tls and https need",
        "    --cert, --self-signed or TLS-SRP. Under TLS-SRP a dns listen URL counts",
        "    as one that uses TLS only with tls or https among its transports. quic",
        "    needs --cert or --self-signed, under TLS-SRP too. surl --aihelp dns says",
        "    how each query is answered. With --dns-transport https, --odoh-target",
        "    serves /.well-known/odohconfigs and answers Oblivious DoH (RFC 9230)",
        "    queries from the zones, --odoh-proxy forwards sealed queries at",
        "    /odoh-proxy to a target over https, --odoh-key <file> or --odoh-seed <n>",
        "    fixes the target's key, and --odoh-proxy-insecure makes the proxy trust",
        "    any target certificate.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheDnsOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(DnsOptionsSectionLines.Select(line => line + NewLine)));
}
