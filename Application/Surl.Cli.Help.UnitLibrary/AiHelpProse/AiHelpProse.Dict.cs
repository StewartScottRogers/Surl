namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>dict</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> DictAbout =>
    [
        "The DICT server (RFC 2229) answers the `DEFINE`, `MATCH` and `SHOW` requests upstream curl sends for `dict://` URLs, and the rest of RFC 2229's commands.",
        "It serves one database, `surl`: each file directly in the served root is a headword, its name the word and its bytes the definition. Headwords are compared case and all; a name that starts with a dot and a directory are never headwords.",
        "`curl dict://127.0.0.1:<port>/d:<word>` asks for the definition of `<word>`, and `m:<word>` for the headwords that match it.",
    ];
}
