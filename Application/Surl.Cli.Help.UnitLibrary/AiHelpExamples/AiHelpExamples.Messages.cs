using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>messages</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] MessagesExamples =>
    [
        Serving(
            "messages",
            "Retain everything published under a topic",
            ["--allow-anonymous", "--topic", "shop/#;retain", "mqtt://127.0.0.1:0/"],
            ["Listening on mqtt://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -d paid mqtt://127.0.0.1:<port>/shop/orders", "curl mqtt://127.0.0.1:<port>/shop/orders"]),
    ];
}
