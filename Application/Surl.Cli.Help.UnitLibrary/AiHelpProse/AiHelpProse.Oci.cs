namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>oci</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> OciAbout =>
    [
        "The OCI registry server answers OCI Distribution Specification v1.1.0 registry requests over HTTP/1.1 on the one served root: a repository `a/b` is the folder `a/b` holding an OCI Image Layout (`oci-layout`, `blobs/<algorithm>/<hex>`, `index.json`), so a blob another protocol wrote is served and a pushed blob is a file. It is an extended server (see the extended topic): it is judged by the distribution specification and the image specification, not by upstream curl, which has no `oci` scheme and reaches it as `https://`.",
        "It serves `GET /v2/`, manifests by tag or digest, blobs by digest with one `Range`, the tag list with `n` and `last`, and the referrers API. Blob uploads (a session with chunks, a single `POST`, a mount), manifest pushes and deletes need `--allow-uploads`, else `403 DENIED`. Every failure carries the specification's JSON `errors` body.",
        "Every `/v2/` request needs `Authorization: Bearer <token>` from the server's own token endpoint, `GET /token?service=surl&scope=repository:<name>:<actions>`, which checks an account's Basic login (`--user`, `--user-file`) and grants `pull`, plus `push` and `delete` under `--allow-uploads`, for 300 seconds. Without a token the answer is `401 UNAUTHORIZED` with `WWW-Authenticate: Bearer realm=\"https://<host>:<port>/token\",service=\"surl\"`, which every registry client follows. With `--allow-anonymous` reads need no token and the token endpoint gives a pull-only token without a login; writes still need one.",
        "`oci` is TLS from the first byte, so an `oci` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic); ALPN offers `http/1.1` only. `--oci-plaintext` serves `oci` as plain HTTP/1.1 instead, with no certificate, the token realm `http://<host>:<port>/token`, and `surl: warning: --oci-plaintext: oci is served as plain HTTP, without TLS` on start; a password login at the token endpoint then also needs `--allow-plaintext-auth`. A request head is bounded by `--max-request-head` and `--head-timeout`, and a blob upload by `--max-filesize` (`413 SIZE_INVALID`).",
    ];
}
