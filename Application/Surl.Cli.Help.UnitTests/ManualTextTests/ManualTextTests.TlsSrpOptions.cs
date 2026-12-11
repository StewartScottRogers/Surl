namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] TlsSrpOptionsSectionLines =>
    [
        "TLS-SRP OPTIONS",
        "",
        "    --tlsauthtype SRP --tlsuser <name> --tlspassword <password> serves every",
        "    TLS listen URL on TCP, and every STARTTLS upgrade, over TLS-SRP (RFC",
        "    5054): TLS 1.2 with a password instead of a certificate, for curl's",
        "    --tlsauthtype SRP. No certificate is sent there, so curl needs -k.",
        "    TLS-SRP secures TCP listeners only: a webtransport listen URL, a DNS over",
        "    QUIC one (--dns-transport quic) and a coaps one with no --user or",
        "    --user-file account still need --cert or --self-signed, else exit 58, and",
        "    with one they serve that certificate. --tlsuser with --tlspassword",
        "    implies --tlsauthtype SRP. --srp-verifiers <file> with --srp-groups",
        "    <file> reads GnuTLS tpasswd and tpasswd.conf files instead or as well.",
        "    --cert (an RSA key, else exit 58) and --self-signed add the RSA-signed",
        "    SRP suites. --cacert, --http3 and --tlsv1.3 cannot be used with it.",
        "    surl --aihelp tls says how each failure is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheTlsSrpOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(TlsSrpOptionsSectionLines.Select(line => line + NewLine)));
}
