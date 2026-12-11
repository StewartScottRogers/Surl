namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] InMemoryModeSectionLines =>
    [
        "IN-MEMORY MODE",
        "",
        "    Without --directory, surl serves an in-memory file system. It starts empty,",
        "    holds at most 256 MiB, touches no disk, and is lost at exit. Uploads into",
        "    it still need --allow-uploads.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheInMemoryModeSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(InMemoryModeSectionLines.Select(line => line + NewLine)));
}
