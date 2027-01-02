namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>exit-codes</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> ExitCodesAbout =>
    [
        "Every exit code surl returns, with what it means and what to do next. The Exit codes section of every other topic lists the codes tied to that topic; this page lists them all.",
        "A failure writes one or more `surl:` lines naming what failed to stderr. A command line refused as it is read often writes `surl: option --<name>: <reason>` or `surl: (N) <message>`, and most option refusals follow theirs with the `try` line.",
        "A failure found once the command line is read writes no `try` line, and usually `surl: (N) <message>`. Some of its lines have no `(N)`: a `--cacert` file that does not exist writes `surl: The file '<path>' provided to --cacert does not exist`, then `surl: option --cacert: is badly used here`, and exits 2.",
        "With `-s` and without `-S`, a failure found once the command line is read writes nothing, and only the exit code says what failed; a refused command line is always written, except that a listen URL whose scheme is not served (exit 1) counts as a failure found once the command line is read.",
    ];
}
