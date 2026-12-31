namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] EchOptionsSectionLines =>
    [
        "ECH OPTIONS",
        "",
        "    --ech-key <file> names an Encrypted Client Hello (RFC 9849) key file in the",
        "    RFC 9934 PEM form: a PKCS #8 PRIVATE KEY block, then an ECHCONFIG block. It",
        "    may be given again, so a test can rotate keys. --throwaway-ech-key",
        "    <public-name> makes a throwaway key for that public name instead, so no",
        "    key file is needed; a repeat replaces the name. Every TLS listener over",
        "    TCP, STARTTLS upgrades included, then serves ECH; QUIC listeners (HTTP/3",
        "    among them) and coaps do not serve it yet.",
        "",
        "    At the info level and above surl writes the list to the start log:",
        "",
        "        surl: ECH configuration list (public name <name>): <base64>",
        "",
        "    curl takes that base64 as",
        "",
        "        curl --ech hard --ech ecl:<base64> <url>",
        "",
        "    A client of an --ech-key file also finds it in the file's ECHCONFIG block.",
        "    A key file that is missing or unusable exits 58.",
        "",
        "    The two options together, either with TLS-SRP or with --tls-max below 1.3,",
        "    and a public name that is not a host name, exit 2.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheEchOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(EchOptionsSectionLines.Select(line => line + NewLine)));
}
