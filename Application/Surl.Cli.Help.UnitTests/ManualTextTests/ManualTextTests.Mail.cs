namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] MailSectionLines =>
    [
        "MAIL",
        "",
        "    The SMTP, IMAP and POP3 servers share one mail store. Without",
        "    --mail-domain a recipient's domain is ignored.",
        "",
        "    --mail-domain <domain> serves mail for a domain, and may be given again",
        "    for more. A domain is compared in its ASCII form, lower-cased, one",
        "    trailing dot dropped; subdomains are not matched. A name that is not a",
        "    domain, or a domain given twice, exits 2. With a domain, SMTP answers a",
        "    recipient outside every --mail-domain \"550 5.7.1 Relaying denied\".",
        "    Under --allow-anonymous the domains are not applied.",
        "",
        "    --mailbox <address>:<password>[;protocols=<scheme>,...] adds a mailbox",
        "    and the account that reads it, and may be given again for more. The",
        "    value is split at its first colon. Both are named by the address with",
        "    its domain in ASCII lower case. The account logs in on smtp, imap and",
        "    pop3 and their TLS twins only, or on the schemes protocols= names. A",
        "    field percent-encodes %, ;, : in the address and , in a scheme. An",
        "    address given twice, outside every --mail-domain, with no --mail-domain,",
        "    equal to a --user name or holding a colon, a scheme no server",
        "    speaks, and a scheme whose server makes no login (gopher, tftp, dict,",
        "    telnet: \"scheme <scheme> has no login\"), exit 2. No refusal shows the",
        "    password.",
        "",
        "    --mailbox-file <file> reads mailboxes from a CSV file (RFC 4180, UTF-8),",
        "    and may be given again for more. The first record names the columns:",
        "    address and password, and protocols if wanted, in any order. Each later",
        "    record is one mailbox, read as --mailbox reads it but without",
        "    percent-encoding; an empty protocols field means the mail schemes. A",
        "    file that cannot be read exits 37, and a malformed record exits 2 with",
        "    \"surl: (2) Mailbox file <file>, line <n>: <reason>\". A start holds at",
        "    most 10000 mailboxes. With -v surl notes \"* Mail domains: <domains>\"",
        "    and \"* Mailbox <address>: logins on <schemes>\" for each mailbox.",
        "",
        "    A mailbox also takes quota=<bytes>, the most bytes its owner's",
        "    mailboxes hold (at least 1; 2k and the like are read), and",
        "    folders=<name>,..., mailboxes created for the owner at start. The CSV",
        "    file takes quota and folders columns; an empty field means the key was",
        "    not given.",
        "",
        "    --mail-alias <address>=<address>,... delivers mail for the first address",
        "    to each of the others, and may be given again for more. --mail-catch-all",
        "    <domain>=<address> delivers mail for any unknown address of a domain to",
        "    one address; without it that mail is discarded. --shared-folder",
        "    <name>=<member>,... shares an IMAP folder with the mailboxes and @groups",
        "    it names. An alias address, catch-all domain or folder name given twice,",
        "    an alias or catch-all with no --mail-domain or outside every one, and an",
        "    alias that is also a mailbox, exit 2. No refusal shows a password.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheMailSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(MailSectionLines.Select(line => line + NewLine)));
}
