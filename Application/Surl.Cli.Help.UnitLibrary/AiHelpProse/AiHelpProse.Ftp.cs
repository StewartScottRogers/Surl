namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>ftp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> FtpAbout =>
    [
        "The FTP server (RFC 959) answers the commands upstream curl sends over a control connection and moves files over a separate data connection, passive (`EPSV`, `PASV`) or active (`curl -P -`, `EPRT`, `PORT`) to the client's own address only. `curl ftp://127.0.0.1:<port>/<file>` reads `<file>`, and a URL ending in `/` lists the directory, which needs `--list-directories`. `curl -T <local file>` writes a file and `curl -Q` sends `DELE`, `MKD`, `RMD` and `RNFR`/`RNTO`, each of which needs `--allow-uploads`; an upload past `--max-filesize` is answered 552 and not kept.",
        "Every login needs an account unless `--allow-anonymous` is given, curl's own anonymous login included, so `curl ftp://...` without `-u` needs `--allow-anonymous`. A refused login is answered 530, and curl exits 67. A password over `ftp://` without TLS is refused unchecked unless `--allow-plaintext-auth` is given (see the auth topic).",
        "With `--cert`, `--self-signed` or TLS-SRP, `ftp://` offers `AUTH TLS` (`curl --ssl-reqd`), and its data connections are then TLS after `PROT P`; with none of them `AUTH` is answered 534, and `curl --ssl-reqd` exits 64. `ftps` is the same server over TLS from the first byte, so an `ftps` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
        "`--max-line` bounds one command line (500 and a close past it), and `--head-timeout` the time to finish one (421 and a close).",
    ];
}
