namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] ConfigFilesSectionLines =>
    [
        "CONFIG FILES",
        "",
        "    -K, --config <file> reads options from a file in curl's config-file",
        "    syntax, in place: its options act as if they stood where the -K stands, so",
        "    a later option overrides one from the file and the file overrides an",
        "    earlier one. It may be given again, and -K - reads standard input once.",
        "    surl reads no file it is not told to read: there is no default file.",
        "",
        "    Each line holds one option and at most its value. A long name may drop its",
        "    dashes (log-file, not --log-file) and is then separated from its value by",
        "    spaces, tabs, = or :; a name with dashes by spaces or tabs only. A value",
        "    holding a space is written in double quotes, where \\\\, \\\", \\t, \\n, \\r",
        "    and \\v are escapes and a backslash before any other character is",
        "    dropped. Blank lines and lines starting with # are skipped, and a # after",
        "    a value starts a comment. A listen URL is written url = <listen URL>;",
        "    --url <listen URL> on the command line adds one too. config = <file>",
        "    reads another file in place, at most 5 files open at once.",
        "",
        "    Unlike curl, surl refuses text after a value, a missing closing quote, a",
        "    file that includes one already being read and a second -K -, and counts",
        "    every line, blank and comment lines too. A refusal names the place,",
        "    <file>:<line>: (<stdin> for -), and exits 2; a file that cannot be read",
        "    exits 37. A file is at most 16 MiB and a line at most 10 MiB, UTF-8.",
        "    On Linux and macOS, a file other users can read is warned at every start",
        "    with \"surl: warning: <file> is readable by other users and may hold",
        "    passwords\"; standard input never is.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheConfigFilesSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(ConfigFilesSectionLines.Select(line => line + NewLine)));
}
