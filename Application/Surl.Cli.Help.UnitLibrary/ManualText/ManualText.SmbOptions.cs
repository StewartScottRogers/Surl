namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>SMB OPTIONS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> SmbOptionsSection =>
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
}
