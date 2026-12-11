namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>tftp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> TftpAbout =>
    [
        "The TFTP server (RFC 1350) listens on UDP and answers read and write requests with the `blksize`, `tsize` and `timeout` options (RFC 2347 to RFC 2349) upstream curl sends, from and into the served root.",
        "`curl tftp://127.0.0.1:<port>/<file>` reads `<file>`; `curl -T <local file> tftp://127.0.0.1:<port>/<file>` writes it, which needs `--allow-uploads`. A missing or refused file is answered with TFTP ERROR 1, a write while uploads are off with ERROR 2, and a write past `--max-filesize` with ERROR 3.",
    ];
}
