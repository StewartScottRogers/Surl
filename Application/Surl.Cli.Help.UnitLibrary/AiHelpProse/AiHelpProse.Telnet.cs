namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>telnet</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> TelnetAbout =>
    [
        "The TELNET server (RFC 854, RFC 855) negotiates options with the client, reports what the client tells it about its terminal and environment, then echoes each line back until the client sends `quit`.",
        "`curl telnet://127.0.0.1:<port>/` carries the session: what curl reads from stdin is sent, and what the server answers is written to stdout. `curl -t <option=value>` sets curl's side of the negotiation.",
        "For a test: script the conversation with the `telnet` store, held whenever a `telnet` listen URL is served (ADR-0205). `--seed 'telnet:set_banner;text=Welcome to router'` sends that banner in place of the default one (empty text sends none), `--seed 'telnet:set_prompt;text=router> '` writes that prompt after the banner and after each answer, and `--seed 'telnet:add_reply;line=show version;reply=version 1.2'` answers that line with the reply, each of its lines ended CRLF (`match` is `exact`, the default, or `prefix`; the first rule added that matches answers, case-sensitively). A line no rule matches is echoed as before, `quit` always ends the session, and with nothing scripted nothing changes. `list_script` lists the rules, `read_lines` reads back the lines clients sent and the rule that answered each, and a reset, snapshot or restore of the `telnet` store forgets, takes or puts back the script. From `Surl.Api`, the control endpoint and `surl-mcp` the same operations run through their generic store operations.",
    ];
}
