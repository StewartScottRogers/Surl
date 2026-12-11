namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>grpc</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> GrpcAbout =>
    [
        "The gRPC server answers gRPC clients for `grpc` and `grpcs` listen URLs. It is an extended server (see the extended topic): it is judged by grpc/grpc's PROTOCOL-HTTP2.md, statuscodes.md and compression.md and the protobuf encoding guide, not by upstream curl, which has no `grpc` scheme. One server answers both schemes and keeps no state.",
        "`grpc` is HTTP/2 with prior knowledge: a connection must begin with the HTTP/2 preface, and any other first bytes are answered `GOAWAY` `PROTOCOL_ERROR` and closed. It serves the built-in `surl.test.Echo` service (`Echo`, `Expand`, `Collect` and `Chat`, with `delay_milliseconds` and `status_code`/`status_message` fields so a test can make a call slow or fail) and server reflection (`grpc.reflection.v1` and `v1alpha`), so `grpcurl` can list and describe it. Messages may be sent identity, `gzip` or `deflate` compressed; `--max-message` and `--max-filesize` bound them. A call's `authorization` (Basic or Bearer) is judged by the accounts allowed on `grpc` (`--user`, `--user-file`); without an account a login is refused unless `--allow-anonymous` is given.",
        "The built-in service is this file, `surl/test/echo.proto`, so a client can call with a `.proto` file instead of reflection:\n\n```proto\nsyntax = \"proto3\";\n\npackage surl.test;\n\nmessage EchoRequest {\n  string message = 1;\n  uint32 count = 2;\n  int32 status_code = 3;\n  string status_message = 4;\n  uint32 delay_milliseconds = 5;\n}\n\nmessage EchoReply {\n  string message = 1;\n  uint32 index = 2;\n}\n\nservice Echo {\n  rpc Echo (EchoRequest) returns (EchoReply);\n  rpc Expand (EchoRequest) returns (stream EchoReply);\n  rpc Collect (stream EchoRequest) returns (EchoReply);\n  rpc Chat (stream EchoRequest) returns (stream EchoReply);\n}\n```",
        "`grpcs` is the same server inside TLS from the first byte, ALPN `h2` only, so a `grpcs` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic). Under TLS-SRP `h2` is never agreed, only `http/1.1`: a client that offers ALPN without `http/1.1`, `h2` alone included, is refused with the alert `no_application_protocol`, and one that offers `http/1.1` or no ALPN is served when it then sends the HTTP/2 preface. The default ports are 80 for `grpc` and 443 for `grpcs`.",
    ];
}
