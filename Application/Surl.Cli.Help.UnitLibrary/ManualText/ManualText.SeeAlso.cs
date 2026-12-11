namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>SEE ALSO</c> section, one line per element.</summary>
    private static IReadOnlyList<string> SeeAlsoSection =>
    [
        "SEE ALSO",
        "",
        "    surl --help all, surl --help category, surl --aihelp, curl(1),",
        "    https://github.com/StewartScottRogers/Surl",
    ];
}
