namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>exit-codes</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> ExitCodesAbout =>
    [
        "Every exit code surl returns, with what it means and what to do next. The Exit codes section of every other topic lists the codes tied to that topic; this page lists them all.",
        "A failure writes a `surl:` line naming what failed to stderr: `surl: (N) <message>` for a failure found once the command line is read, or `surl: option --<name>: <reason>` and the `try` line for a refused command line.",
        "With `-s` and without `-S`, a failure found once the command line is read writes nothing, and only the exit code says what failed; a refused command line is always written, except that a listen URL whose scheme is not served (exit 1) counts as a failure found once the command line is read.",
    ];
}
