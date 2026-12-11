namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] SeeAlsoSectionLines =>
    [
        "SEE ALSO",
        "",
        "    surl --help all, surl --help category, surl --aihelp, curl(1),",
        "    https://github.com/StewartScottRogers/Surl",
    ];

    [TestMethod]
    public void Text_HasTheSeeAlsoSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(SeeAlsoSectionLines.Select(line => line + NewLine)));
}
