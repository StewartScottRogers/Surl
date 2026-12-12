namespace Surl.Protocol.Abstractions;

/// <summary>
/// How an <see cref="IHttpAuthenticationSession"/> judged one request (ADR-0032, section 6).
/// The HTTP server decides nothing about methods: it acts on this verdict alone.
/// </summary>
/// <param name="Outcome">Whether the request is served, challenged or refused.</param>
/// <param name="WwwAuthenticateValues">
/// The <c>WWW-Authenticate</c> values to send, written as one field each, in order.
/// </param>
/// <param name="AccountName">
/// The account logged in, or <see langword="null"/> when the request is anonymous or refused. On
/// a verdict carrying a <see cref="BodyCheck"/>, the account whose signature the head already
/// verified, pending the body's check (AWS Signature Version 4 with a sent content hash, which
/// every S3 request has; ADR-0108 decision 4.4), and <see langword="null"/> when the signature
/// itself waits for the body.
/// </param>
/// <param name="CheckedLogin">
/// The credentials checked on this request and the answer, which the server writes to the
/// verbose log as <see cref="CheckedLogin.Note"/>; <see langword="null"/> when nothing was checked
/// (no credentials, a plain-text secret refused unchecked, a handshake's continuation step, a
/// login whose check waits for the body).
/// </param>
/// <param name="BodyCheck">
/// On a <see cref="HttpAuthenticationOutcome.Proceed"/> verdict, the rest of a login that binds
/// the body (ADR-0045): the server reads the body, hashes it, and serves the request only as the
/// verdict this check returns says. <see langword="null"/> when the head alone decides.
/// </param>
/// <param name="Refusal">
/// On a refused or challenged verdict, why, when the method that judged it can tell (AWS
/// Signature Version 4, ADR-0108 decision 4.4); <see langword="null"/> otherwise. The HTTP server
/// ignores it.
/// </param>
/// <param name="ChunkSignatures">
/// On an accepted verdict for a request whose <c>x-amz-content-sha256</c> is
/// <c>STREAMING-AWS4-HMAC-SHA256-PAYLOAD</c> (ADR-0108 decision 4.5), the chain each
/// <c>aws-chunked</c> chunk's signature is checked against; <see langword="null"/> otherwise.
/// </param>
/// <param name="SignatureMismatch">
/// On a verdict refusing a Signature Version 4 signature that did not match
/// (<see cref="HttpAuthenticationRefusal.BadSignature"/>), the canonical request and string to
/// sign the server computed; <see langword="null"/> on every other verdict, including a
/// <see cref="HttpAuthenticationRefusal.BadSignature"/> with nothing computed to compare (a signed
/// header the request does not carry, a target with no path, a matching signature a fault refused)
/// and a refused chunk signature, which <see cref="ChunkSignatures"/> answers.
/// </param>
/// <param name="ResponseFields">
/// On a challenged or refused verdict, response fields the HTTP server adds after the <c>WWW-Authenticate</c> fields, such as
/// DPoP's <c>DPoP-Nonce</c> (RFC 9449 section 9; ADR-0223 decision 6); <see langword="null"/> for none, which leaves the answer as it was.
/// </param>
public sealed record HttpAuthenticationVerdict(
    HttpAuthenticationOutcome Outcome,
    IReadOnlyList<string> WwwAuthenticateValues,
    string? AccountName,
    CheckedLogin? CheckedLogin = null,
    IHttpRequestBodyCheck? BodyCheck = null,
    HttpAuthenticationRefusal? Refusal = null,
    IHttpChunkSignatureChain? ChunkSignatures = null,
    AwsSigV4SignatureMismatch? SignatureMismatch = null,
    IReadOnlyList<KeyValuePair<string, string>>? ResponseFields = null);
