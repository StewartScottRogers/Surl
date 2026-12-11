namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] DescriptionSectionLines =>
    [
        "DESCRIPTION",
        "",
        "    surl is the server-side mate of curl: for each request upstream curl makes,",
        "    surl is the server that answers it. Where curl [options] <url> names what",
        "    to fetch, surl [options] <url> names what to listen on. surl --version",
        "    names the schemes this build serves.",
        "",
        "    Options and listen URLs may come in any order and are read left to right;",
        "    the first error ends the reading, and nothing is served. After -- every",
        "    argument is a listen URL.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheDescriptionSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(DescriptionSectionLines.Select(line => line + NewLine)));
}
