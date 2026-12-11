using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>coap</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] CoapExamples =>
    [
        Serving("coap", "Serve CoAP",["coap://127.0.0.1:0/"], ["Listening on coap://127.0.0.1:<port>/"], [], []),
    ];
}
