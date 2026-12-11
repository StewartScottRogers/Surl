namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] McpOptionsSectionLines =>
    [
        "MCP OPTIONS",
        "",
        "    The extended MCP server answers mcp and mcps listen URLs over Streamable",
        "    HTTP at /mcp. mcp is plain HTTP on port 80; mcps is TLS from the first",
        "    byte on port 443 and needs --cert, --self-signed or TLS-SRP. Logins are",
        "    judged by the accounts allowed on mcp, or --allow-anonymous.",
        "    surl --aihelp mcp says how each request is answered.",
        "",
    ];

    [TestMethod]
    public void Text_HasTheMcpOptionsSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(McpOptionsSectionLines.Select(line => line + NewLine)));
}
