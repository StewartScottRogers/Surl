namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] HttpOptionsSectionLines =>
    [
        "HTTP OPTIONS",
        "",
        "    --http3 also serves HTTP/3 over QUIC on UDP for every https listen URL,",
        "    at the same address and port as its TCP listener, and adds",
        "    Alt-Svc: h3=\":<port>\"; ma=86400 to its HTTP/1.x and HTTP/2 answers. It",
        "    is off by default. Without an https listen URL or with --tls-max below",
        "    1.3 it exits 2. With --cacert, HTTP/3 requires a client certificate too,",
        "    as TCP does. With -v, surl writes the UDP port it serves HTTP/3 on. surl",
        "    --aihelp http says how each request is answered.",
        "",
        "    With --list-directories a directory named with its trailing slash is",
        "    answered with an HTML index of links to its entries, and one named",
        "    without it is redirected there (301). Without the option both are 404.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheHttpOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(HttpOptionsSectionLines.Select(line => line + NewLine)));
}
