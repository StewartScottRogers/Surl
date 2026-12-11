using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>mail</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] MailExamples =>
    [
        Serving(
            "mail",
            "Serve a mail domain's mailboxes from a CSV file",
            ["--mail-domain", "example.com", "--mailbox-file", "mailboxes.csv", "imap://127.0.0.1:0/"],
            ["Listening on imap://127.0.0.1:<port>/"],
            [],
            ["curl -u ann@example.com:secret imap://127.0.0.1:<port>/"])
            with { Precondition = AiHelpExamplePrecondition.MailboxFileExists },
        Serving(
            "mail",
            "Give a mailbox's folders their special uses",
            ["--mail-domain", "example.com", "--mailbox", "ann@example.com:pw;folders=Sent=sent,Drafts=drafts,Archive", "imap://127.0.0.1:0/"],
            ["Listening on imap://127.0.0.1:<port>/"],
            [],
            ["curl -u ann@example.com:pw imap://127.0.0.1:<port>/"]),
    ];
}
