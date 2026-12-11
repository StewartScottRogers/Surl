namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>IN-MEMORY MODE</c> section, one line per element.</summary>
    private static IReadOnlyList<string> InMemoryModeSection =>
    [
        "IN-MEMORY MODE",
        "",
        "    Without --directory, surl serves an in-memory file system. It starts empty,",
        "    holds at most 256 MiB, touches no disk, and is lost at exit. Uploads into",
        "    it still need --allow-uploads.",
        "",
    ];
}
