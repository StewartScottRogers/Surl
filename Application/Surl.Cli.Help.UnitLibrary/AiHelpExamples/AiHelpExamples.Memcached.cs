using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The <c>memcached</c> topic's examples.</summary>
    private static AiHelpExample[] MemcachedExamples =>
    [
        Serving(
            "memcached",
            "For a test: serve a memcached cache without accounts",
            ["--allow-anonymous", "memcached://127.0.0.1:0/"],
            ["Listening on memcached://127.0.0.1:<port>/"],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            []),
    ];
}
