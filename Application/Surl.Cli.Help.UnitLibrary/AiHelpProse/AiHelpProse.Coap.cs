namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>coap</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> CoapAbout =>
    [
        "The CoAP server answers CoAP clients for `coap` listen URLs, and CoAP over DTLS 1.2 for `coaps` ones, on UDP. It is an extended server (see the extended topic): it is judged by RFC 7252, with RFC 7959 for block-wise transfers and RFC 7641 for observation, not by upstream curl, which has no `coap` scheme. The default ports are 5683 for `coap` and 5684 for `coaps`.",
        "It serves the files of the served root as resources: `GET` reads one with an ETag, Max-Age 60 and a Content-Format, and answers `2.03` to a current ETag; `PUT`, `POST` and `DELETE` write them, and need `--allow-uploads`. A `GET` of `/.well-known/core` lists the files (RFC 6690) under `--list-directories`. Block1 and Block2 split a transfer, and a `GET` with Observe 0 registers an observer that is notified when the file changes, whichever protocol changed it.",
        "`coap` is NoSec: no peer is authenticated. Without `--allow-anonymous`, a read over `coap` is served only while no `--user-ldap` directory serves `coap` and `coap` has never had an account to log in to: once it has had one, configured or added while surl runs, a read needs a login, which a NoSec peer cannot give, even after the last is removed through `--control`, until a reset or restore returns a state in which it never had one (see the auth topic). `--allow-anonymous` serves every read. A write over `coap` needs `--allow-anonymous` as well as `--allow-uploads`; a refusal is `4.01`.",
        "`coaps` handshakes DTLS 1.2 in three modes. The PreSharedKey mode takes each account as a key: the PSK identity is the user name and the key is its password (`--user`, `--user-file`). The Certificate and RawPublicKey modes serve `--cert` or `--self-signed` (see the tls topic); a client certificate is checked against `--cacert` when it is given. A `coaps` listen URL needs `--cert`, `--self-signed` or an account, else it exits 58, under TLS-SRP too: TLS-SRP does not secure DTLS, and its `--tlsuser` and `--srp-verifiers` accounts are not pre-shared keys. A PSK peer or one with a verified client certificate is authenticated; one that only encrypts is not.",
    ];
}
