namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>gopher</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> GopherAbout =>
    [
        "The Gopher server (RFC 1436) answers one selector per connection. The selector is read as a percent-encoded path into the served root: a file is sent byte for byte, and a directory as an RFC 1436 menu when `--list-directories` is given.",
        "A selector that names nothing, a directory while listings are off, and anything the served root refuses are all answered with the same fixed error menu, which never echoes the selector.",
        "`gophers` is the same server over TLS from the first byte, so a `gophers` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic).",
    ];
}
