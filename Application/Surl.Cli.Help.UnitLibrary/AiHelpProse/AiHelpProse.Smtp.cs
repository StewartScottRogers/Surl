namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>smtp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> SmtpAbout =>
    [
        "The SMTP server (RFC 5321) receives the mail upstream curl sends. `curl --mail-from <address> --mail-rcpt <address> -T <file> smtp://127.0.0.1:<port>/<domain>` sends `<file>` as one message, which is stored in the `INBOX` of each recipient whose local part names an account; a recipient that names no account is answered as one that does, and its copy is discarded. `curl smtp://127.0.0.1:<port>/` with nothing to send is answered with the `HELP` reply.",
        "`MAIL` needs a login unless `--allow-anonymous` is given, when every recipient's copy goes to one anonymous `INBOX`. `curl -u user:password` logs in with `AUTH` and a SASL mechanism `--auth` accepts (see the auth topic); over `smtp://` without STARTTLS, PLAIN and LOGIN are not offered unless `--allow-plaintext-auth` is given, and CRAM-MD5 is.",
        "With `--cert`, `--self-signed` or TLS-SRP, `smtp://` offers STARTTLS (`curl --ssl-reqd`); with none of them STARTTLS is answered 454. `smtps` is the same server over TLS from the first byte, so an `smtps` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
        "Without `--directory` the mail store lives in memory only; with it, it is kept in `<path>/.surl/mail` and loaded at start, and an index or message file that cannot be read or does not parse exits 37. A message past `--max-filesize`, counted with the `Return-Path` and `Received` fields surl adds (and, with `--mail-delivered-to`, the `Delivered-To` lines of the owner whose copy is longest), is answered 552 and not stored.",
    ];
}
