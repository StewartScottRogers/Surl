using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>xmpp</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] XmppExamples =>
    [
        Serving("xmpp", "Serve XMPP", ["--allow-anonymous", "xmpp://127.0.0.1:0/"], ["Listening on xmpp://127.0.0.1:<port>/"], ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"], []),
        Serving(
            "xmpp",
            "For a test: seed a roster item and a message waiting for an offline account",
            ["--allow-anonymous", "--seed", "xmpp:add_roster_item;account=juliet@127.0.0.1;contact=romeo@127.0.0.1;name=Romeo;subscription=both", "--seed", "xmpp:add_offline_message;account=juliet@127.0.0.1;from=romeo@127.0.0.1;body=Wherefore art thou?", "xmpp://127.0.0.1:0/"],
            ["Listening on xmpp://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
    ];
}
