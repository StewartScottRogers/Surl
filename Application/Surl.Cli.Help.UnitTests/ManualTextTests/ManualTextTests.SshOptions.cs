namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] SshOptionsSectionLines =>
    [
        "SSH OPTIONS",
        "",
        "    The SSH server answers scp and sftp listen URLs, and each needs a host key.",
        "    --hostkey <file> names one SSH host private key, and may be given again to",
        "    add more, one per key type. --throwaway-hostkey asks for a throwaway RSA",
        "    host key instead, made at start, and cannot be used with --hostkey. --pass",
        "    <phrase> decrypts a --hostkey key as it does a --key. With neither, an scp",
        "    or sftp listen URL exits 2. A --hostkey file that cannot be read exits 37,",
        "    and one surl cannot use exits 2, naming the file. With -v, surl writes each",
        "    host key's SHA-256 and MD5 hashes, the values curl pins a host key with.",
        "",
        "    --authorized-keys <user:file> names the OpenSSH authorized_keys file whose",
        "    public keys <user> may log in with, and may be given again for other",
        "    users. The value is split at its first colon, so a Windows path after it",
        "    keeps its drive colon; a user given twice is refused. A file that cannot",
        "    be read exits 37, and a line that is not a key exits 2, naming the line.",
        "    Password logins are checked against --user and --user-file.",
        "",
        "    --hostcert <file> names one OpenSSH host certificate for a --hostkey key,",
        "    as ssh-keygen -h writes it, and may be given again for other key types.",
        "    The key is then also offered under its certificate algorithms. A file",
        "    that cannot be read exits 37, and one surl cannot use exits 2, naming it.",
        "",
        "    --allow-weak-ssh-algorithms also offers SSH algorithms built on SHA-1, MD5,",
        "    CBC, RC4, 3DES and 1024-bit Diffie-Hellman, and lets a --hostkey file hold",
        "    an RSA key shorter than 2048 bits or a DSA key. A start that gives it",
        "    writes a \"surl: warning:\" line saying so.",
        "",
        "    --ssh-ciphers <names> and --ssh-macs <names> narrow the SSH offer to the",
        "    comma-separated ciphers or MACs named, in the order named, as sshd's",
        "    Ciphers and MACs do. A name surl does not offer, or a weak one without",
        "    --allow-weak-ssh-algorithms, exits 2, naming it. surl --aihelp ssh lists",
        "    the names.",
        "",
        "    --allow-tcp-forwarding lets a logged-in SSH client open TCP connections to",
        "    loopback through surl, as a bastion. --tcp-forwarding-destination <dest>,",
        "    repeatable and needing it, widens that to <host>[:<ports>] or *. A name",
        "    must pass two checks: the name must be listed, and surl connects only to",
        "    the addresses it resolves to that are loopback or listed. Listing a name",
        "    allows no address, so list both:",
        "",
        "        surl --throwaway-hostkey --user alice:secret --allow-tcp-forwarding",
        "             --tcp-forwarding-destination db.test:5432",
        "             --tcp-forwarding-destination 10.1.0.5:5432 sftp://127.0.0.1:2222/",
        "",
        "    Each start writes a \"surl: warning:\" line for the switch and for each",
        "    destination. With -v, a refused open says which check refused it.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheSshOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(SshOptionsSectionLines.Select(line => line + NewLine)));
}
