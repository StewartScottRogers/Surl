using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>ldap</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] LdapExamples =>
    [
        Serving(
            "ldap",
            "For a test: accept a simple bind over plain LDAP",
            ["--allow-plaintext-auth", "-u", "alice:secret", "ldap://127.0.0.1:0/"],
            ["Listening on ldap://127.0.0.1:<port>/"],
            ["surl: warning: --allow-plaintext-auth: passwords and tokens are accepted over unencrypted connections"],
            ["curl -u alice:secret ldap://127.0.0.1:<port>/"]),
    ];
}
