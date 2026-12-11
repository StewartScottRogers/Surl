namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>mcp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> McpAbout =>
    [
        "The MCP server answers the Model Context Protocol over Streamable HTTP for `mcp` and `mcps` listen URLs. It is an extended server (see the extended topic): it is judged by the MCP specification of 2025-06-18 (https://modelcontextprotocol.io/specification/2025-06-18), not by upstream curl, which has no `mcp` scheme and reaches it as `http://` or `https://`.",
        "The endpoint is `/mcp` on the listen URL's host and port (a listen URL carries no path). A client POSTs JSON-RPC messages there, starting with `initialize`, which answers the session ID in `Mcp-Session-Id` that every later request carries; `serverInfo` names `surl` and its version. The tools it offers read and write the one content store the other servers share.",
        "`mcp` is plain HTTP/1.1 on port 80 and has no plaintext option, the scheme is the plain one. `mcps` is TLS from the first byte on port 443 with ALPN `http/1.1` only, so an `mcps` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic), else surl exits 58. Logins are judged by the policy over the accounts allowed on `mcp` (see the auth topic).",
        "`mcp+stdio:` serves one MCP session on surl's own standard input and output (newline-delimited JSON-RPC), for a client that starts surl as a program, e.g. `surl mcp+stdio:`. It is the only listen URL of its run (surl exits 2 beside another), names no host, port or path, and takes no login: the client that started surl is trusted, and the tools run as the anonymous caller under the same option gates (`--list-directories`, `--allow-uploads`). Standard output holds only MCP messages: every log line goes to standard error, and `--trace` or `--log-file` to `-` is refused. `mcp+stdio:` takes neither `--fault` nor `--control` (surl exits 2): the session is outside the serving engine, which applies faults and is what `--control` controls. The `surl` program has no one to publish the session to; a program that serves it through `McpStdioComposition.ServeAsync` gets the exchange on the event publisher it passes. The session ends, exit 0, when its input ends. `SURL_EXTENSIONS=0` turns it off like every extended scheme.",
    ];
}
