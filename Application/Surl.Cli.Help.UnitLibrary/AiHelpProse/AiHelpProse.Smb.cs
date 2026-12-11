namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>smb</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> SmbAbout =>
    [
        "The SMB server speaks SMB version 1 (`NT LM 0.12`), the only dialect upstream curl uses for `smb://` and `smbs://` URLs. Each top-level directory of the served root is a share, named by the URL's first path segment: `curl -u user:password smb://127.0.0.1:<port>/<share>/<file>` downloads `<share>/<file>`, and `curl -T <local file> -u user:password smb://127.0.0.1:<port>/<share>/<file>` uploads it, which needs `--allow-uploads` and replaces a file already there. A missing share or file, a directory, or a name the content rules hide makes curl exit 78; an upload without `--allow-uploads` exits 9, and one past `--max-filesize` exits 25 with the partial file deleted.",
        "curl logs in with NTLMv1, so a session setup is refused unless `--auth` names `ntlmv1` and the user and password match an account (`-u` or `--user-file`), or `--allow-anonymous` is given, when every session setup is accepted as a guest. The domain curl sends is ignored. A refused session setup ends the connection and curl exits 67; one refused because `--auth` does not name `ntlmv1` writes `SMB session setup refused: ntlmv1 is not in --auth`. NTLMv1 sends no password, so no `--allow-plaintext-auth` is needed, but its responses are open to offline cracking: `smbs` keeps them off the wire.",
        "A message longer than `--max-message` (at most 131071 bytes, SMB's 17-bit length) is answered with an error and the session goes on; a client that sends no negotiate within `--head-timeout` is disconnected.",
        "`smbs` is the same server over TLS from the first byte, so an `smbs` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). Both schemes default to port 445.",
    ];
}
