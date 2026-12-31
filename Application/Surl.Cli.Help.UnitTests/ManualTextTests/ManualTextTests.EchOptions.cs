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
        "    <public-name> asks for a throwaway key for that public name instead, so no",
        "    key file is needed; a repeat replaces the name. No listener serves ECH",
        "    yet: surl reads and checks both options and nothing else happens.",
        "",
        "    A client gets the ECHConfigList of an --ech-key file from the file: it is",
        "    the base64 in the ECHCONFIG block, which curl takes as",
        "",
        "        curl --ech hard --ech ecl:<base64> <url>",
        "",
        "    No throwaway key is made yet; once surl serves ECH it is to write the list",
        "    to the start log at the info level and above.",
        "",
        "    The two options together, either with TLS-SRP or with --tls-max below 1.3,",
        "    and a public name that is not a host name, exit 2.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheEchOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(EchOptionsSectionLines.Select(line => line + NewLine)));
}
