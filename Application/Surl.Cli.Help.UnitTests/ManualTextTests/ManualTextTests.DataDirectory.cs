namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] DataDirectorySectionLines =>
    [
        "DATA DIRECTORY",
        "",
        "    --directory <path> serves the files under <path> and keeps service state",
        "    under <path>/.surl/. The .surl folder is never served, even with",
        "    --serve-dot-files: a read of it is answered as a missing entry, a listing",
        "    leaves it out, and an upload into it is refused. What a caller who may not",
        "    read a share writes under that share's name is kept in",
        "    <path>/.surl/hidden-share-names and served back only under that name.",
        "",
        "    While it runs, surl holds a lock on <path>/.surl/lock, so one surl at a",
        "    time serves a data directory; a second one started on it exits 124. The",
        "    lock file stays at exit, and the operating system releases the lock when",
        "    surl ends, even when it is killed.",
        "",
        "    A path that is missing, not a directory or unreadable exits 37; surl does",
        "    not create it. A .surl folder or lock file that cannot be created exits 23,",
        "    so a read-only directory cannot be served.",
        "",
        "    The MQTT server keeps its retained messages on the message bus, in",
        "    <path>/.surl/bus/retained, and loads them at start; when that file is",
        "    missing it reads an older <path>/.surl/mqtt/retained-messages once. A",
        "    file that cannot be read or does not parse exits 37.",
        "",
        "    The SMTP, IMAP and POP3 servers share the mail store in <path>/.surl/mail,",
        "    an index and one file per message, and load it at start; an index or",
        "    message file that cannot be read or does not parse exits 37. Without",
        "    --directory, the mail store lives in memory only.",
        "",
        "    The LDAP server reads its directory from",
        "    <path>/.surl/ldap/directory.ldif, LDIF content records, once at start;",
        "    with a missing file the directory is empty at start, and a file that",
        "    cannot be read or is not LDIF the directory can hold exits 37. Without",
        "    --directory, the directory is empty at start. While surl runs with",
        "    --control, the endpoint's POST /v1/directory can add entries in memory;",
        "    the file is never written.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheDataDirectorySectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(DataDirectorySectionLines.Select(line => line + NewLine)));
}
