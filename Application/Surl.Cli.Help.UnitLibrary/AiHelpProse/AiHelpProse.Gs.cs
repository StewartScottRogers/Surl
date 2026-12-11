namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>gs</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> GsAbout =>
    [
        "The Google Cloud Storage server answers Google Cloud Storage XML API requests over HTTP/1.1 for `gs` listen URLs, on the one served root, the same content store the other file servers use: each top-level folder is a bucket and the path under it is the object name, so a file another protocol wrote is an object and the reverse. It is an extended server (see the extended topic): it is judged by the Cloud Storage XML API documentation, not by upstream curl, which has no `gs` scheme and reaches it as `https://`.",
        "By default every request must carry a login of the accounts (`--user`, `--user-file`; see the auth topic): a V4 HMAC signature (`Authorization: GOOG4-HMAC-SHA256 ...`, the user name the access key and the password its secret) or an `Authorization: Bearer <token>` the accounts hold. With `--allow-anonymous` unauthenticated reads are served and unauthenticated writes are still refused `401`. Writes also need `--allow-uploads`, and listings `--list-directories`.",
        "`gs` is TLS from the first byte, as Google's endpoint is, so a `gs` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic), and with none of them it exits 58; ALPN offers `http/1.1` only. `--gs-plaintext` serves `gs` as plain HTTP/1.1 instead, with no certificate, and writes `surl: warning: --gs-plaintext: gs is served as plain HTTP, without TLS` on start; a bearer token over it then also needs `--allow-plaintext-auth`. The default port is 443.",
        "The same listener also answers the Cloud Storage JSON API, which the Google client libraries speak when `STORAGE_EMULATOR_HOST` names the server: paths under `/storage/v1/`, `/upload/storage/v1/` and `/download/storage/v1/` are JSON, any other path is the XML API, and both read and write the same objects. It serves bucket and object reads and listings, `alt=media` downloads, media, multipart and resumable uploads, `patch`, `update`, `delete`, `copyTo`, `rewriteTo` and `compose`. Authentication on it is Bearer only (`Authorization: Bearer <token>`, a token an account holds; a `GOOG4-HMAC-SHA256` signature is refused `400`), and everything else it does not serve (bucket creation and deletion, ACLs, IAM, notifications and the like) is answered `501 notImplemented`.",
    ];
}
