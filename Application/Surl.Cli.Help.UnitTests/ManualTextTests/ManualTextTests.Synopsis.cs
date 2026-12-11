namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] SynopsisSectionLines =>
    [
        "SYNOPSIS",
        "",
        "    surl [options] <url>...",
        "",
    ];

    [TestMethod]
    public void Text_HasTheSynopsisSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(SynopsisSectionLines.Select(line => line + NewLine)));
}
