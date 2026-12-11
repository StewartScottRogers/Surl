namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] SharesAndBucketsSectionLines =>
    [
        "SHARES AND BUCKETS",
        "",
        "    --share <name>=<path>[;readonly][;protocols=<scheme>,...] serves the",
        "    folder <path> as the top-level folder <name> of the served files, and may",
        "    be given again for more shares. The path is read like --directory's and",
        "    must be an existing directory, with or without --directory. A share hides",
        "    a root entry of its name, and every server that serves files reaches it.",
        "    readonly refuses every write in it, and protocols= limits it to the",
        "    schemes named, each admitting its TLS twin. A name that is not one path",
        "    segment exits 2 (\"surl: (2) option --share: share <name> is not a valid",
        "    folder name\"), so does a path that overlaps --directory or another share",
        "    (\"share <name> overlaps <other>\"), and a path that is not a directory",
        "    exits 37.",
        "",
        "    --share-access <share>=<member>:<r|rw>,... says who may use a share, and",
        "    may be given again for more shares. A member is an account name, or @ and a",
        "    group's name; r reads, and rw also writes (a write still needs",
        "    --allow-uploads and a share without readonly). A share with an access",
        "    option is closed to everyone it does not name, and a caller it excludes",
        "    finds it missing. The member @everyone grants every caller, anonymous ones",
        "    included, and is warned. A share no option names stays open as the root is.",
        "",
        "    --bucket <name>=<path> maps a bucket name of the object-storage servers",
        "    onto the content path <path>, such as /media/photos.",
        "",
        "    A share, a bucket or a --share-access share given twice, a bucket named as",
        "    a share, and a --share-access naming no --share exit 2 as the command line",
        "    is read; no such refusal shows a path. With -v surl notes \"* Share <name>:",
        "    <path>\" and \"* Bucket <name>: <path>\".",
        "",
    ];

    [TestMethod]
    public void Text_HasTheSharesAndBucketsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(SharesAndBucketsSectionLines.Select(line => line + NewLine)));
}
