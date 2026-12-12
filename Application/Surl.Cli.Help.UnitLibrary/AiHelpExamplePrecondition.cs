namespace Surl.Cli.Help;

/// <summary>What must be true before an <see cref="AiHelpExample"/> is run (ADR-0046 decision 6).</summary>
public enum AiHelpExamplePrecondition
{
    /// <summary>Nothing: the example runs as it is.</summary>
    None,

    /// <summary><c>&lt;path&gt;</c> is an existing directory no other surl holds.</summary>
    DataDirectoryExists,

    /// <summary><c>&lt;path&gt;</c> is an existing directory; no surl need serve it.</summary>
    DirectoryExists,

    /// <summary>Another surl is serving <c>&lt;path&gt;</c> with <c>--directory</c>.</summary>
    DataDirectoryHeldByAnotherSurl,

    /// <summary>
    /// <c>http.keytab</c> is a keytab holding an AES key for an <c>HTTP</c> principal, and
    /// <c>users.txt</c> a <c>--user-file</c>.
    /// </summary>
    KeytabAndUserFileExist,

    /// <summary>
    /// <c>surl.cfg</c> is a config file holding the line <c>url = http://127.0.0.1:0/</c>.
    /// </summary>
    ConfigFileExists,

    /// <summary>
    /// <c>mailboxes.csv</c> is a <c>--mailbox-file</c> with the header <c>address,password</c> and
    /// the record <c>ann@example.com,secret</c>.
    /// </summary>
    MailboxFileExists,

    /// <summary><c>host.key</c> is a <c>--hostkey</c> file holding an RSA private key of 2048 bits.</summary>
    HostKeyFileExists,

    /// <summary><c>token.txt</c> is a <c>--control-token-file</c> whose first line is a token of 32 to 1024 visible ASCII characters.</summary>
    ControlTokenFileExists,
}
