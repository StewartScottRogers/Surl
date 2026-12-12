using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>dns</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] DnsExamples =>
    [
        Serving("dns", "Serve DNS over UDP and TCP, zone transfers allowed", ["--allow-zone-transfer", "dns://127.0.0.1:0/"], ["Listening on dns://127.0.0.1:<port>/"], [], []),
        Serving(
            "dns",
            "For a test: serve Oblivious DNS over HTTPS as a target and a proxy, over a throwaway certificate",
            ["--dns-transport", "https", "--self-signed", "--odoh-target", "--odoh-proxy", "--odoh-proxy-insecure", "dns://127.0.0.1:0/"],
            ["Listening on dns://127.0.0.1:<port>/"],
            ["surl: warning: --odoh-proxy-insecure lets the Oblivious DoH proxy trust any target certificate", "surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k -o configs.bin https://127.0.0.1:<port>/.well-known/odohconfigs"]),
    ];
}
