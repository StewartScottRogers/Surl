namespace Surl.Cli.Help;

public static partial class ManualText
{
    /// <summary>The manual's <c>DESCRIPTION</c> section, one line per element.</summary>
    private static IReadOnlyList<string> DescriptionSection =>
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
}
