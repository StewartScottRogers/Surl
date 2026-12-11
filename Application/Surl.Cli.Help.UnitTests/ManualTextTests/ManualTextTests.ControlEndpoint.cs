namespace Surl.Cli.Help;

public sealed partial class ManualTextTests
{
    private static string[] ControlEndpointSectionLines =>
    [
        "CONTROL ENDPOINT",
        "",
        "    --control <listen URL> --control-token-file <file> asks for the test",
        "    control endpoint, which lets a test suite not written in .NET drive surl",
        "    over HTTP and JSON. The listen URL is http only, on localhost,",
        "    127.0.0.0/8 or [::1]; the first line of the file is the bearer token.",
        "    Another scheme or host, --control without --control-token-file and the",
        "    token file without --control are refused, exit 2. Otherwise surl reads the",
        "    token file at start, serves the endpoint and writes \"Control endpoint",
        "    listening on <url>\" after the Listening on lines. The routes are in",
        "    ADR-0124 and ADR-0136. POST /v1/reset, POST /v1/snapshots and POST",
        "    /v1/snapshots/<id>/restore take the query key stores, store names",
        "    separated by commas; without it every store is acted on, and a named",
        "    store on disk refuses. Naming one of mail and accounts keeps the two",
        "    agreeing. GET /v1/stores lists every store with its seed, read and list",
        "    operations and their arguments, and POST",
        "    /v1/stores/<store>/operations/<operation> runs one with a JSON body",
        "    {\"arguments\":{...}}: 404 for an unknown store or operation, 400 for a bad",
        "    body or argument, 409 when the store refuses. GET /v1/events takes the",
        "    query key change. surl-mcp's list_store_operations and",
        "    run_store_operation do the same:",
        "",
        "        surl --aihelp control",
        "",
    ];

    [TestMethod]
    public void Text_HasTheControlEndpointSectionWordForWord() =>
        StringAssert.Contains(ManualText.Text, string.Concat(ControlEndpointSectionLines.Select(line => line + NewLine)));
}
