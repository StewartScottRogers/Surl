namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] SmbOptionsSectionLines =>
    [
        "SMB OPTIONS",
        "",
        "    The SMB server answers smb and smbs listen URLs with SMB version 1: each",
        "    top-level directory of the served root is a share. curl logs in with",
        "    NTLMv1, so a session setup needs --auth ntlmv1 and an account, or",
        "    --allow-anonymous; the domain curl sends is ignored. Uploads need",
        "    --allow-uploads. smbs needs --cert, --self-signed or TLS-SRP.",
        "    surl --aihelp smb says how each request is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheSmbOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(SmbOptionsSectionLines.Select(line => line + NewLine)));
}
