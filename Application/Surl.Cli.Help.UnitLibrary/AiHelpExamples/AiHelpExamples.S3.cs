using Surl.Protocol.Abstractions;

namespace Surl.Cli.Help;

public static partial class AiHelpExamples
{
    /// <summary>The examples of the <c>s3</c> topic's examples, in ADR-0046 decision 7's order.</summary>
    private static AiHelpExample[] S3Examples =>
    [
        Serving(
            "s3",
            "For a test: serve S3 over HTTPS with a throwaway certificate",
            ["--self-signed", "-u", "AKIAIOSFODNN7EXAMPLE:secret", "s3://127.0.0.1:0/"],
            ["Listening on s3://127.0.0.1:<port>/"],
            ["surl: warning: --self-signed: serving a throwaway certificate; clients must skip verification (curl -k)"],
            ["curl -k --aws-sigv4 aws:amz:us-east-1:s3 -u AKIAIOSFODNN7EXAMPLE:secret https://127.0.0.1:<port>/<bucket>/<key>"]),
        Serving(
            "s3",
            "For a test: serve S3 as plain HTTP for an http:// endpoint",
            ["--s3-plaintext", "-u", "AKIAIOSFODNN7EXAMPLE:secret", "s3://127.0.0.1:0/"],
            ["Listening on s3://127.0.0.1:<port>/"],
            ["surl: warning: --s3-plaintext: s3 is served as plain HTTP, without TLS"],
            ["curl --aws-sigv4 aws:amz:us-east-1:s3 -u AKIAIOSFODNN7EXAMPLE:secret http://127.0.0.1:<port>/<bucket>/<key>"]),
    ];
}
