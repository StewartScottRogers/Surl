namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>compression</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> CompressionAbout =>
    [
        "`--compression-dictionary <path>[;match=<pattern>][;match-dest=<dest>[,<dest>...]][;id=<text>]` (repeatable, at most 16; the `-K` line is `compression-dictionary`) marks a file of the served content as a compression dictionary (RFC 9842) for the `http`, `https` and HTTP/3 servers. A `GET` of the file answers with `Use-As-Dictionary`; a request whose `Available-Dictionary` is that file's SHA-256 and whose path fits `match` (default `/*`) is answered with `Content-Encoding: dcz` or `dcb` when `Accept-Encoding` offers it.",
        "The path starts with `/`. `match` is a URL pattern path made of literals, `*` and `:name`; a `;`, `=` or `%` inside a value is written `%3B`, `%3D` or `%25`. The file need not exist at start. Without the option no dictionary is served and every answer is as before.",
    ];
}
