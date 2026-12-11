namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>azure-storage</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> AzureStorageAbout =>
    [
        "The Azure Storage server answers the Azure Blob Storage and Azure Data Lake Storage Gen2 REST APIs over HTTP/1.1 for `az`, `abfs` and `abfss` listen URLs. It is an extended server (see the extended topic): it is judged by the Azure Storage REST API documentation, not by upstream curl, which has no `az`, `abfs` or `abfss` scheme.",
        "It serves the one served root, the same content store the other file servers use: each top-level folder is a container, and the path under it is the blob name or the Data Lake path, so a file another protocol wrote is a blob and the reverse. `az` is the Blob service; `abfs` and `abfss` are the Data Lake (DFS) service.",
        "`az` and `abfss` are TLS from the first byte, so an `az` or `abfss` listen URL needs `--cert`, `--self-signed` or TLS-SRP (see the tls topic); ALPN offers `http/1.1` only. `abfs` is plain HTTP/1.1 and needs no certificate. `--az-plaintext` serves `az` as plain HTTP/1.1 too, with no certificate, and writes `surl: warning: --az-plaintext: az is served as plain HTTP, without TLS` on start; a bearer token over it then also needs `--allow-plaintext-auth`. `az`, `abfs` and `abfss` default to ports 443, 80 and 443.",
        "Requests are judged by the accounts (`--user`, `--user-file`; see the auth topic) as the `az` scheme: a login is needed unless `--allow-anonymous` is given.",
        "A blob is addressed by the account-host form or the path-style form. Path-style, `az://<ip>/<account>/<container>/<blob>`, reads the first path segment as an account only when the `Host` is an IP literal or `localhost` and that segment names a configured account (`--user <account>:<key>`); otherwise, and always when no account is named (anonymous or bearer-only), the first segment is the container.",
        "Listings are off by default: List Containers, List Blobs and the Data Lake lists need `--list-directories`, and without it each is answered `403 AuthorizationPermissionMismatch`.",
    ];
}
