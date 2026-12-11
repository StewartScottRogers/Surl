namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>pop3</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> Pop3About =>
    [
        "The POP3 server (RFC 1939) serves the `INBOX` of the mail store the SMTP server delivers into, so mail sent over `smtp://` is retrieved over `pop3://` in the same run. `curl -u user:password pop3://127.0.0.1:<port>/` lists the messages, `curl -u user:password pop3://127.0.0.1:<port>/1` retrieves message 1, and `curl -X '<command>'` sends any other command, such as `DELE`, `TOP` or `UIDL`; a message `DELE` marks is removed only when the session ends with `QUIT`.",
        "Every maildrop command needs a login unless `--allow-anonymous` is given, when it opens one anonymous maildrop. `curl -u user:password` logs in with `USER` and `PASS`, with `AUTH` and a SASL mechanism `--auth` accepts (`curl --login-options AUTH=<mech>`, see the auth topic), or with `APOP` when `--auth` names apop (`curl --login-options AUTH=+APOP`); over `pop3://` without STLS, `USER`, PLAIN and LOGIN are not offered unless `--allow-plaintext-auth` is given, and CRAM-MD5 is. One session at a time holds a maildrop: a second login to it is answered `-ERR [IN-USE]`, and curl exits 67.",
        "With `--cert`, `--self-signed` or TLS-SRP, `pop3://` offers STLS (`curl --ssl-reqd`); with none of them STLS is answered `-ERR STLS not available`. `pop3s` is the same server over TLS from the first byte, so a `pop3s` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
        "Without `--directory` the mail store lives in memory only; with it, it is kept in `<path>/.surl/mail` and loaded at start, and an index or message file that cannot be read or does not parse exits 37. A command line longer than `--max-line` is answered `-ERR Command line too long, closing`, and one not finished within `--head-timeout` `-ERR Timeout waiting for a command, closing`.",
    ];
}
