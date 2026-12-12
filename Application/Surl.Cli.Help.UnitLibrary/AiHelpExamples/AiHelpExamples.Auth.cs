using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>auth</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] AuthExamples =>
    [
        Serving("auth", "Require a login", ["-u", "alice:secret", HttpListenUrl], [ListeningOnHttp], [], ["curl --digest -u alice:secret http://127.0.0.1:<port>/"]),
        Refused(
            "auth",
            "An LDAP account source over clear text",
            ["--user-ldap", "ldap://127.0.0.1:389/dc=example,dc=com;plaintext", HttpListenUrl],
            ["surl: (2) --user-ldap plaintext needs --allow-plaintext-auth"],
            SurlExitCode.FailedInit),
        Serving(
            "auth",
            "Read Kerberos service keys for Negotiate",
            ["--auth", "negotiate", "--keytab", "http.keytab", "--user-file", "users.txt", "http://0.0.0.0:8080/"],
            ["Listening on http://0.0.0.0:<port>/"],
            ["surl: warning: --auth: accepted methods are negotiate"],
            [])
            with { Precondition = AiHelpExamplePrecondition.KeytabAndUserFileExist },
        Serving(
            "auth",
            "For a test: an OAuth 2.0 token endpoint; fetch a token, then call the API with it (the token differs every run)",
            ["--oauth2-client", "app:s3cret", "--oauth2-allow-http", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --oauth2-allow-http: OAuth 2.0 secrets and tokens may travel in clear text on a plain http listener"],
            [
                "curl -u app:s3cret -d grant_type=client_credentials http://127.0.0.1:<port>/oauth2/token",
                "curl --oauth2-bearer <token> http://127.0.0.1:<port>/hello.txt",
            ]),
        Serving(
            "auth",
            "For a test: an OpenID Connect provider; read its discovery document and signing keys",
            ["--oauth2-public-client", "tv", "--oauth2-allow-http", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --oauth2-allow-http: OAuth 2.0 secrets and tokens may travel in clear text on a plain http listener"],
            [
                "curl http://127.0.0.1:<port>/.well-known/openid-configuration",
                "curl http://127.0.0.1:<port>/oauth2/jwks",
            ]),
        Serving(
            "auth",
            "For a test: a device flow, approved through the control endpoint (the codes differ every run)",
            ["--oauth2-public-client", "tv", "--oauth2-allow-http", "--control", "http://127.0.0.1:0", "--control-token-file", "token.txt", HttpListenUrl],
            [ListeningOnHttp, "Control endpoint listening on http://127.0.0.1:<port>/"],
            [
                "surl: warning: --oauth2-allow-http: OAuth 2.0 secrets and tokens may travel in clear text on a plain http listener",
                "surl: warning: --control: a test control endpoint on http://127.0.0.1:<port>/ can change this server's files, mail, messages, accounts and faults",
            ],
            [
                "curl -d client_id=tv http://127.0.0.1:<port>/oauth2/device",
                "curl -H \"Authorization: Bearer <control-token>\" -H \"Content-Type: application/json\" -d \"{\\\"arguments\\\":{\\\"user_code\\\":\\\"<user_code>\\\",\\\"account\\\":\\\"alice\\\"}}\" http://127.0.0.1:<control-port>/v1/stores/oauth2/operations/approve_device",
                "curl -d client_id=tv -d grant_type=urn:ietf:params:oauth:grant-type:device_code -d device_code=<device_code> http://127.0.0.1:<port>/oauth2/token",
            ])
            with { Precondition = AiHelpExamplePrecondition.ControlTokenFileExists },
        Serving(
            "auth",
            "Refuse a Bearer token: a token is taken only with a DPoP proof (RFC 9449); the 401 says DPoP error=\"invalid_token\"",
            ["--user", ":t0ken", "--dpop-required", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -i -H \"Authorization: Bearer t0ken\" http://127.0.0.1:<port>/"]),
        Serving(
            "auth",
            "For a test: answer every path under /private/ with a Privacy Pass challenge naming the issuer (RFC 9577)",
            ["--privacy-pass-issuer", "--privacy-pass-seed", "7", "--privacy-pass-issuer-name", "issuer.example", "--require-private-token", "/private/", HttpListenUrl],
            [ListeningOnHttp, "privacy pass issuer key id FF9A01ABB1A1DE1DE688B6F40F3ADC89AB0A57A483C55635353E01F4D966B8A1"],
            ["surl: warning: --privacy-pass-seed makes the Privacy Pass issuer key and minted tokens predictable"],
            ["curl -i http://127.0.0.1:<port>/private/report.txt"]),
        Refused(
            "auth",
            "A Privacy Pass token key with no path to guard",
            ["--privacy-pass-token-key", "issuer.pem", HttpListenUrl],
            ["surl: (2) --privacy-pass-token-key: needs --require-private-token"],
            SurlExitCode.FailedInit),
        Refused(
            "auth",
            "Privacy Pass token type 1 (private verification) with no issuer, whose secret key alone checks a type 1 token",
            ["--privacy-pass-type", "1", "--require-private-token", "/private/", HttpListenUrl],
            ["surl: (2) --privacy-pass-type: type 1 needs --privacy-pass-issuer, since only the issuer's secret key checks a type 1 token"],
            SurlExitCode.FailedInit),
    ];
}
