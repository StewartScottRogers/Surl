namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>SYNOPSIS</c> section, one line per element.</summary>
    private static IReadOnlyList<string> SynopsisSection =>
    [
        "SYNOPSIS",
        "",
        "    surl [options] <url>...",
        "",
    ];
}
