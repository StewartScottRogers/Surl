using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>http</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] HttpExamples =>
    [
        Serving("http", "Serve HTTP", [HttpListenUrl], [ListeningOnHttp], [], ["curl -I http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: make every POST /orders answer 201",
            ["--allow-anonymous", "--seed", "routes:add_route;method=POST;path=/orders;status=201;body=created", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -d x http://127.0.0.1:<port>/orders"]),
        Serving(
            "http",
            "For a test: answer POST /graphql with JSON",
            [
                "--allow-anonymous",
                "--seed",
                "routes:add_route;method=POST;path=/graphql;status=200;content_type=application/json;body={\"data\":{\"ok\":true}}",
                HttpListenUrl,
            ],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl --json '{\"query\":\"{ ok }\"}' http://127.0.0.1:<port>/graphql"]),
        Serving(
            "http",
            "For a test: answer a Connect call with exact bytes",
            [
                "--allow-anonymous",
                "--seed",
                "routes:add_route;method=POST;path=/pkg.Service/Method;content_type=application/connect+proto;body_base64=AAAAAAQKAmhp",
                HttpListenUrl,
            ],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl --data-binary @call.bin -H \"Content-Type: application/connect+proto\" http://127.0.0.1:<port>/pkg.Service/Method"]),
        Serving(
            "http",
            "For a test: answer two requests with RateLimit headers, then 429",
            [
                "--allow-anonymous",
                "--seed",
                "routes:add_route;method=GET;path=/api/*;status=200;headers=RateLimit: limit=2, remaining=1, reset=30;times=2",
                "--seed",
                "routes:add_route;method=GET;path=/api/*;status=429;headers=RateLimit: limit=2, remaining=0, reset=30%0ARetry-After: 30",
                "--add-header",
                "/api/*=RateLimit-Policy: 2;w=30",
                HttpListenUrl,
            ],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -i http://127.0.0.1:<port>/api/items"]),
        Serving(
            "http",
            "For a test: send a 103 Early Hints before the answer",
            [
                "--allow-anonymous",
                "--seed",
                "routes:add_route;method=GET;path=/p;status=200;body=hello;interim=103%0ALink: </s.css>%3B rel%3Dpreload",
                HttpListenUrl,
            ],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl -sS -i http://127.0.0.1:<port>/p"]),
        Serving(
            "http",
            "For a test: add Structured Fields to every answer",
            ["--add-header", "*=Cache-Status: surl; hit", "--add-header", "*=Priority: u=2, i", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -i http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: put a Content-Digest on one file",
            ["--add-header", "/a.txt=Content-Digest: sha-256=:RK/0qy18MlBSVnWgjwz6lZEWjP/lF5HF9bvEF8FabDg=:", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -i http://127.0.0.1:<port>/a.txt"]),
        Serving(
            "http",
            "For a test: set a session cookie on every reply",
            ["--set-cookie", "session=t1;Path=/;HttpOnly", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -c jar.txt http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: list a folder as a WebDAV collection",
            ["--webdav", "--list-directories", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -X PROPFIND -H \"Depth: 1\" http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: serve writable WebDAV, make a folder and move a file",
            ["--webdav", "--allow-uploads", "--allow-anonymous", "--list-directories", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            [
                "curl -T a.txt http://127.0.0.1:<port>/a.txt",
                "curl -X MKCOL http://127.0.0.1:<port>/dir/",
                "curl -X MOVE -H \"Destination: http://127.0.0.1:<port>/dir/b.txt\" http://127.0.0.1:<port>/a.txt",
            ]),
        Serving(
            "http",
            "For a test: lock a file for 30 seconds with repeatable tokens",
            ["--webdav", "--allow-uploads", "--allow-anonymous", "--list-directories", "--random-seed", "7", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            [
                "curl -X LOCK -H \"Timeout: Second-30\" --data-binary '<D:lockinfo xmlns:D=\"DAV:\"><D:lockscope><D:exclusive/></D:lockscope><D:locktype><D:write/></D:locktype></D:lockinfo>' http://127.0.0.1:<port>/a.txt",
                "curl -T a.txt http://127.0.0.1:<port>/a.txt",
            ]),
        Serving(
            "http",
            "For a test: serve a stream of two events and resume it",
            ["--seed", "sse:add_stream;path=/events;text=retry: 1000%0A%0Aid: 1%0Adata: one%0A%0Aid: 2%0Adata: two%0A%0A", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -N http://127.0.0.1:<port>/events", "curl -N -H \"Last-Event-ID: 1\" http://127.0.0.1:<port>/events", "curl -N -H \"Last-Event-ID: 2\" http://127.0.0.1:<port>/events"]),
        Serving(
            "http",
            "For a test: hold a stream open for events pushed live",
            ["--seed", "sse:add_stream;path=/live;open=true", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -N http://127.0.0.1:<port>/live"]),
        Serving(
            "http",
            "Take a Bearer-token account only with a DPoP proof (RFC 9449)",
            ["--user", ":t0ken", "--dpop-required", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -i -H \"Authorization: Bearer t0ken\" http://127.0.0.1:<port>/"]),
        Serving(
            "http",
            "For a test: be a Privacy Pass issuer and need a private token at /hello.txt (RFC 9577, 9578)",
            ["--privacy-pass-issuer", "--privacy-pass-seed", "7", "--require-private-token", "/hello.txt", HttpListenUrl],
            [ListeningOnHttp, "privacy pass issuer key id FF9A01ABB1A1DE1DE688B6F40F3ADC89AB0A57A483C55635353E01F4D966B8A1"],
            ["surl: warning: --privacy-pass-seed makes the Privacy Pass issuer key and minted tokens predictable"],
            ["curl -i http://127.0.0.1:<port>/hello.txt", "curl -i http://127.0.0.1:<port>/.well-known/private-token-issuer-directory"]),
        Serving(
            "http",
            "For a test: be an Oblivious HTTP gateway and a relay to it, and read the key configuration (RFC 9458)",
            ["--ohttp-gateway", "/gateway", "--ohttp-relay", "/relay=http://127.0.0.1:8080/gateway", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -o keys.bin http://127.0.0.1:<port>/gateway", "curl -I http://127.0.0.1:<port>/.well-known/ohttp-gateway"]),
        Serving(
            "http",
            "For a test: give the Oblivious HTTP gateway the same key every run",
            ["--ohttp-gateway", "/gateway", "--ohttp-seed", "7", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --ohttp-seed makes the Oblivious HTTP gateway key and every response nonce predictable"],
            ["curl -o keys.bin http://127.0.0.1:<port>/gateway"]),
        Serving(
            "http",
            "For a test: create, append to and complete a tus upload (ADR-0221)",
            ["--allow-uploads", "--allow-anonymous", "--resumable-uploads", "--random-seed", "7", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            [
                "curl -i -X POST -H \"Tus-Resumable: 1.0.0\" -H \"Upload-Length: 11\" http://127.0.0.1:<port>/report.bin",
                "curl -i -X PATCH -H \"Tus-Resumable: 1.0.0\" -H \"Upload-Offset: 0\" -H \"Content-Type: application/offset+octet-stream\" --data-binary \"hello world\" http://127.0.0.1:<port>/.surl-uploads/<id>",
            ]),
        Serving(
            "http",
            "For a test: break a resumable upload's append, then ask where it stopped",
            ["--allow-uploads", "--allow-anonymous", "--resumable-uploads", "--fault", "drop;after-received-bytes=5;command=PATCH", HttpListenUrl],
            [ListeningOnHttp],
            [
                "surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)",
                "surl: warning: --fault: 1 fault rule(s) make this server misbehave on purpose",
            ],
            [
                "curl -i -X PATCH -H \"Tus-Resumable: 1.0.0\" -H \"Upload-Offset: 0\" -H \"Content-Type: application/offset+octet-stream\" --data-binary \"hello world\" http://127.0.0.1:<port>/.surl-uploads/<id>",
                "curl -I -H \"Tus-Resumable: 1.0.0\" http://127.0.0.1:<port>/.surl-uploads/<id>",
            ]),
        Serving(
            "http",
            "For a test: be an OTLP/HTTP receiver, post a span with curl and read it back (ADR-0212)",
            ["--allow-anonymous", "--otlp-receiver", HttpListenUrl],
            [ListeningOnHttp],
            ["surl: warning: --allow-anonymous: most requests and logins are accepted without checking credentials (see surl --help --allow-anonymous)"],
            ["curl --json @span.json http://127.0.0.1:<port>/v1/traces"]),
        Serving(
            "http",
            "For a test: serve a different file to a mobile client hint (ADR-0226)",
            ["--accept-ch", "/=Sec-CH-UA-Mobile", "--vary", "/=Sec-CH-UA-Mobile:?1=mobile.html", HttpListenUrl],
            [ListeningOnHttp],
            [],
            ["curl -i http://127.0.0.1:<port>/", "curl -i -H \"Sec-CH-UA-Mobile: ?1\" http://127.0.0.1:<port>/"]),
        Refused(
            "http",
            "An Oblivious HTTP key with no gateway to hold it",
            ["--ohttp-key", "gateway.key", HttpListenUrl],
            ["surl: (2) --ohttp-key: needs --ohttp-gateway"],
            SurlExitCode.FailedInit),
        Refused(
            "http",
            "HTTP/3 needs an https listen URL",
            ["--http3", HttpListenUrl],
            ["surl: option --http3: " + CommandLineParser.NeedsAnHttpsListenUrl, "surl: " + CommandLineFailure.TryHelpLine],
            SurlExitCode.FailedInit),
    ];
}
