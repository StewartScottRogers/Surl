namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] OciOptionsSectionLines =>
    [
        "OCI OPTIONS",
        "",
        "    The extended OCI registry server answers oci listen URLs over TLS with the",
        "    OCI Distribution Specification: each folder of the served root holding an",
        "    OCI Image Layout is a repository. Every /v2/ request needs a Bearer token",
        "    from its own /token endpoint, which takes an account's Basic login, or",
        "    --allow-anonymous for pull-only reads. Pushes and deletes need",
        "    --allow-uploads. oci needs --cert, --self-signed or TLS-SRP, or",
        "    --oci-plaintext to serve it as plain HTTP. surl --aihelp oci says how each",
        "    request is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheOciOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(OciOptionsSectionLines.Select(line => line + NewLine)));
}
