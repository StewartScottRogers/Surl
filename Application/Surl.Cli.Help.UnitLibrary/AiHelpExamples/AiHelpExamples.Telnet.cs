using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>telnet</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] TelnetExamples =>
    [
        Serving("telnet", "Serve TELNET", ["telnet://127.0.0.1:0/"], ["Listening on telnet://127.0.0.1:<port>/"], [], ["curl telnet://127.0.0.1:<port>/"]),
        Serving(
            "telnet",
            "For a test: script a banner, a prompt and a reply",
            ["--seed", "telnet:set_banner;text=Welcome to router", "--seed", "telnet:set_prompt;text=router> ", "--seed", "telnet:add_reply;line=show version;reply=version 1.2", "telnet://127.0.0.1:0/"],
            ["Listening on telnet://127.0.0.1:<port>/"],
            [],
            ["curl telnet://127.0.0.1:<port>/"]),
    ];
}
