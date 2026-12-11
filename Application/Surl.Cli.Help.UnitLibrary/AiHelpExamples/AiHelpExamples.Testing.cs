using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>testing</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] TestingExamples =>
    [
        Serving(
            "testing",
            "For a test: accept a password over plain HTTP",
            ["--allow-plaintext-auth", "-u", "alice:secret", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections"],
            ["curl -u alice:secret http://127.0.0.1:<port>/"]),
        Serving(
            "testing",
            "For a test: cut every download off after 4000000 bytes with a graceful close",
            ["--fault", "drop;after-bytes=4000000;close=graceful", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --fault: 1 fault rule(s) make this server misbehave on purpose"],
            ["curl -C - -O http://127.0.0.1:<port>/big.bin"]),
        Serving(
            "testing",
            "For a test: seed an account before any listener binds",
            ["--seed", "accounts:add_account;user_name=alice;password=secret", "--allow-plaintext-auth", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections"],
            ["curl --digest -u alice:secret http://127.0.0.1:<port>/"]),
        Refused(
            "testing",
            "A seed naming a store this instance does not hold",
            ["--seed", "nosuchstore:add", HttpListenUrl],
            ["surl: --seed nosuchstore:add: no store named 'nosuchstore' is held by this instance"],
            SurlExitCode.FailedInit),
    ];
}
