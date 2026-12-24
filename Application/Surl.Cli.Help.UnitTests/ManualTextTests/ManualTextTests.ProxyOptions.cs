namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] ProxyOptionsSectionLines =>
    [
        "PROXY OPTIONS",
        "",
        "    -x, --proxy <listen URL> makes one listener an HTTP proxy (http://) or an",
        "    HTTPS proxy (https://, which needs --cert and --key, --self-signed or",
        "    TLS-SRP), and may be given again; a bare http:// listen URL stays the",
        "    HTTP server.",
        "    -x, --proxy also takes socks4, socks4a, socks5 and socks5h listen URLs,",
        "    which make one listener a SOCKS proxy. The default ports are curl's: 443",
        "    for https:// and 1080 for the other five. The HTTP and HTTPS proxy",
        "    forwards absolute-form requests and tunnels CONNECT; the SOCKS proxy",
        "    serves CONNECT only. Each connects to loopback origins only, unless",
        "    --proxy-allow-origin <address[/prefix]> adds a range (* admits every",
        "    origin and warns). -U, --proxy-user <user:password> and --proxy-user-file",
        "    <file> are the proxies' accounts, apart from --user's; with none a proxy",
        "    asks for no login, except that a SOCKS5 listener with --keytab checks the",
        "    ticket of a client that offers GSS-API. --proxy-auth <methods> takes",
        "    --auth's words for the HTTP and HTTPS proxy alone, not SOCKS; digest,basic",
        "    by default. surl --aihelp proxy and surl --aihelp socks say more.",
        "",
        "    A masque listen URL judges each CONNECT and Upgrade by the same accounts.",
        "    A missing or wrong login is answered 407, over HTTP/3 and over HTTP/1.1;",
        "    there is no HTTP/2 form. surl --aihelp masque says more.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheProxyOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(ProxyOptionsSectionLines.Select(line => line + NewLine)));
}
