namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] NameSectionLines =>
    [
        "NAME",
        "",
        "    surl - the server-side mate of curl",
        "",
    ];

    [TestMethod]
    public void Text_HasTheNameSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(NameSectionLines.Select(line => line + NewLine)));
}
