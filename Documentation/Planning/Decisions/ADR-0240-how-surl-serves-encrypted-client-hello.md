# ADR-0240 — How surl serves Encrypted Client Hello

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-30,
  in BL-3100 (part of BL-3089).
- **Amends:** [ADR-0002](ADR-0002-mirror-the-curl-ports-project-map.md) decision 3's table
  (decision 10 below).

This record decides. Nothing in it is built when it is accepted: BL-3101 to BL-3107 build it,
with the follow-ups BL-3100 filed (listed under Consequences).

## Context

`curl --ech hard --ech ecl:<config> https://...` against `surl` ends with exit 101
(`ECH required`), because no `surl` listener decrypts an ECH offer. `--ech grease` works.

- The specification is **RFC 9849**, "TLS Encrypted Client Hello" (March 2026), the RFC that
  draft-ietf-tls-esni became. Extension `encrypted_client_hello` and `ECHConfig` version are
  `0xfe0d`; `ech_outer_extensions` is `0xfd00`.
- The key file format is **RFC 9934**, "Privacy-Enhanced Mail (PEM) File Format for Encrypted
  ClientHello (ECH)" (March 2026).
- curl 8.21.0 does ECH with its OpenSSL builds (`lib/vtls/openssl.c`, `ossl_init_ech`). Measured
  here with the static 8.21.0 build pinned in `UpstreamCurlBuilds.json`.
- `SslStream` has no ECH, so serving it takes the hand-built TLS 1.3 (`Surl.Tls13`,
  `Surl.Tls13Stream`) and the hand-built HPKE (`Surl.Cryptography.Hpke`).

### Measured

Recorded on 2026-12-30 on Windows with `Record-CurlExchange.ps1` and the static 8.21.0 build
(SHA-256 `589C8E4D...2648`), `-sS -v -k --resolve inner.test:<port>:127.0.0.1
https://inner.test:<port>/`, the recorder answering nothing (curl then exits 35). The files are
in `Cryptography/Surl.Tls13.UnitTests/Fixtures/Ech`; each `.bin` is the whole first TLS record,
five-byte header included.

| File | What it is |
| --- | --- |
| `static-8.21.0-win-ech-hard.bin` | `--ech hard --ech ecl:<the list below>` |
| `static-8.21.0-win-ech-grease.bin` | `--ech grease` |
| `ech-config-list.bin` | the `ECHConfigList` handed to curl: `config_id` 7, X25519, AES-128-GCM and ChaCha20-Poly1305, `maximum_name_length` 64, `public_name` `public.test` |
| `throwaway-test-ech-key.pem` | its key, in RFC 9934 form. **A throwaway test key, made for these fixtures with OpenSSL, protecting nothing.** |

- `--ech hard`: outer SNI `public.test`; outer extension type outer, HKDF-SHA256, AES-128-GCM,
  `config_id` 7, `enc` 32 bytes, payload 176 bytes; no `renegotiation_info` or
  `ec_point_formats` (the offer is TLS 1.3 only). `Surl.Cryptography.Hpke` opens the payload
  with the fixture key and RFC 9849's `info` and AAD. The inner hello has an empty session ID,
  cipher suites `1302 1303 1301`, SNI `inner.test`, ALPN `h2` and `http/1.1`, the inner ECH
  extension, and `ech_outer_extensions` naming `000A 0016 0017 0031 000D 002B 002D 0033`; then
  zero padding.
- `--ech grease`: outer SNI `inner.test` (the real name), a random `config_id` (178 in the
  recording), `enc` 32 bytes, payload 144 bytes. It does not open with the fixture key.

## Decision

### 1. Options

| Option | Meaning |
| --- | --- |
| `--ech-key <file>` | Serve ECH with the key and configurations in an RFC 9934 PEM file. Repeatable, so a test can rotate keys. |
| `--throwaway-ech-key <public-name>` | A `testing` option: make an ECH key at start, for this public name, and serve ECH with it. The key is written nowhere and dies with the server. A repeat replaces the earlier name. |

Without either, `surl` behaves as before: the extension is ignored and nothing about ECH is
sent. No option turns GREASE, `retry_configs` or trial decryption on or off.

Refused with `SurlExitCode.FailedInit` (2): both options together; either with
`--tlsauthtype SRP` (TLS-SRP is TLS 1.2); either with a `--tls-max` below 1.3; a public name
that is not a dot-separated list of LDH labels of at most 63 octets and 254 in all, with no
leading or trailing dot, or whose last label is all digits or `0x` followed by hex digits
(RFC 9849 section 6.1.7). Both options apply to every TLS listener of the run. Neither makes a
listener use TLS by itself, and neither replaces `--cert` or `--self-signed`.

### 2. The key file

RFC 9934: a PKCS #8 `PRIVATE KEY` block, then an `ECHCONFIG` block holding the base64 of an
`ECHConfigList`. `surl` requires the private key and exactly one of each block, and the key
must be X25519. It uses the configurations of version `0xfe0d` whose `kem_id` is
DHKEM(X25519, HKDF-SHA256) and whose `public_key` is the file key's; there must be at least
one, and every cipher suite such a configuration lists must be HKDF-SHA256 with AES-128-GCM or
ChaCha20-Poly1305, so a client can never pick one `surl` cannot open. Other configurations in
the file are not served. The files' served configurations, in the order given, are **the
server's list**. Encrypted PEM keys are not part of RFC 9934 and are not read.

A file that is missing, unreadable, malformed, holds no key, or whose key matches no
configuration is `TlsFileLoadException` with a new `TlsFileLoadFailure.EchKeyUnusable`, which
ends the start with `SurlExitCode.CertificateProblem` (58) and
`(58) Could not load the ECH key: <why>`.

### 3. The throwaway key

`surl` can make one: X25519, a random `config_id`, both suites (AES-128-GCM first),
`maximum_name_length` 64, the given `public_name`, no extensions. All its randomness, the
`config_id` included, comes from an injected `RandomNumberGenerator`.

### 4. How a test gets the `ECHConfigList`

- At start, at the info level and above, one line to the start log:
  `surl: ECH configuration list (public name <name>): <base64>`. It is the whole server's list;
  `<name>` is the first configuration's. A test hands the base64 to
  `curl --ech hard --ech ecl:<base64>`. `surl-mcp` has it in its start log.
- With `--ech-key` the test also has it already, in the file's `ECHCONFIG` block.
- `Surl.Api` exposes the list on the running server, at every log level.

No option writes the list to a file, and curl's HTTPS-record route is not needed: `surl`'s
`dns` server can already publish whatever a test seeds.

### 5. Offers surl cannot accept

`surl` matches by `config_id` only (no trial decryption), trying every served configuration
with that id that lists the offered suite. It does not check the outer SNI against
`public_name`.

GREASE, an unknown `config_id`, an unoffered suite and a payload that does not open are one
case (RFC 9849 section 7.1): `surl` goes on with the outer ClientHello and, having keys, puts
the server's list in `encrypted_client_hello` `retry_configs` in EncryptedExtensions.
`retry_configs` is sent in that case only: never when ECH was accepted, never to a hello
without the extension, never without keys. `--ech grease` still exits 0. A real stale
configuration ends with curl's `ech_required` alert and exit 101, when curl accepts the
certificate for the public name (decision 6).

With keys configured, these abort with `illegal_parameter`: an unknown `ECHClientHello` type;
type `inner` in the ClientHello on the wire; an opened inner hello with no inner-type extension
or offering TLS 1.2 or below; and the padding and `ech_outer_extensions` faults of section 5.1.

### 6. Certificates

A listener has one certificate, and it serves both names; there is no second certificate for
the public name. A client that is rejected verifies it for `public_name`, so:

- `--self-signed` puts every served `public_name` among the throwaway certificate's names,
  beside the listen hosts.
- With `--cert`, `surl` warns at start when the certificate does not cover a served
  `public_name`. It still starts: an accepted offer is verified against the inner name only.

`--cacert` client verification is unchanged. A rejected client answers it with an empty
Certificate, as RFC 9849 requires, and is refused.

### 7. HelloRetryRequest

As RFC 9849 sections 7.1.1 and 7.2.1. When ECH was accepted, the HelloRetryRequest carries
the 8-byte `hrr_accept_confirmation`, and the second ClientHello is opened with the same HPKE
context: extension absent is `missing_extension`; a changed suite or `config_id`, or a
non-empty `enc`, is `illegal_parameter`; a payload that does not open is `decrypt_error`. When
ECH was rejected, or GREASE, the retry goes on with the outer hello, the second payload is not
opened, no `encrypted_client_hello` goes into the HelloRetryRequest (the RFC's eight random
bytes are optional), and `retry_configs` is still sent. Accepted `ServerHello.random` carries
`accept_confirmation` (section 7.2).

### 8. Which listeners serve ECH

- **Implicit TLS and `STARTTLS`** (`https`, `smtp`, `ftp` and its data connections, and every
  other TLS listener that goes through `ServerTlsHandshake`): yes. With keys configured, a
  ClientHello carrying the extension and offering TLS 1.3 goes to the hand-built
  `Tls13ServerStream` on every platform; every other hello takes the path it takes without
  keys. A ClientHello split over several TLS records still goes to `SslStream`, which ignores
  the extension.
- **QUIC** (HTTP/3, WebTransport, MASQUE, DNS over QUIC): yes. It uses the same
  `TlsServerHandshake`, so it needs only the keys passed through `Surl.Quic`.
- **DTLS** (`coaps`): no. `Surl.Dtls` is DTLS 1.2, and ECH needs version 1.3.
- **TLS-SRP**: no, and refused (decision 1).

### 9. Inner and outer names

`TlsSession.ServerName` is the name of the ClientHello the handshake ran on: the inner name
when ECH was accepted, the outer SNI otherwise. `TlsSession` also gains the ECH outcome (not
offered, accepted, rejected; GREASE counts as rejected, since the server cannot tell them
apart) and, when accepted, the outer SNI, shown where the exchange's TLS session is recorded.

### 10. Project references and HPKE

`Surl.Tls13.UnitLibrary` and `Surl.Networking.UnitLibrary` reference
`Surl.Cryptography.Hpke.UnitLibrary`. This adds to ADR-0002 decision 3's table; neither is a
protocol server, and no protocol server gains a reference.

RFC 9849 section 9's mandatory suite, and ChaCha20-Poly1305, are what `Surl.Cryptography.Hpke`
has, so curl needs nothing more. RFC 9180 has these it lacks, which a key file made elsewhere
could name: KEMs DHKEM over P-256, P-384, P-521 and X448; KDFs HKDF-SHA384 and HKDF-SHA512;
AEAD AES-256-GCM. A follow-up task adds them and widens decision 2.

## Consequences

- BL-3101 to BL-3107 build this. BL-3100 also filed follow-ups: BL-3136 (ECH on QUIC
  listeners, decision 8), BL-3137 (the outcome and outer name on `TlsSession`, decision 9),
  BL-3138 (the public name in the throwaway certificate and the `--cert` warning, decision 6)
  and BL-3139 (the remaining HPKE algorithms, decision 10).
- The `surl --aihelp`, help and manual texts for the two options are BL-3105's.
- A HelloRetryRequest and an accepted offer are not measured yet: no `surl` can answer one.
  BL-3107 measures both.
- Measured by BL-3107 on 2026-12-30 with the static 8.21.0 build on Windows against `surl`
  (`UpstreamCurlUsesEncryptedClientHelloWithSurlTests`): an accepted offer exits 0, also through a
  HelloRetryRequest (`--curves ffdhe4096:x25519`, `surl` serving no ffdhe4096), and curl reports
  `ECH: result: status is succeeded`; a stale list with `--ech hard -k` exits 101; `--ech grease`
  exits 0. With `-k` against a certificate that does not name the inner name, curl accepts the offer
  and reports `status is bad name (tolerated without peer verification)`.

## Amendments

### Amendment 1 (2026-12-31, BL-3139): every RFC 9180 algorithm

Decided by Claude under Stewart's delegation. `Surl.Cryptography.Hpke` now has every RFC 9180
base-mode KEM, KDF and sealing AEAD, so decision 2 is widened:

- The key file's private key may be X25519, X448, P-256, P-384 or P-521 (PKCS #8; an
  `ecPublicKey` key names its curve). `surl` derives the public key from it and serves the
  version `0xfe0d` configurations whose `kem_id` is that key's DHKEM and whose `public_key` is
  the derived one. A configuration's `public_key` for a NIST curve is the uncompressed point.
- Every cipher suite such a configuration lists may be any of HKDF-SHA256, HKDF-SHA384 and
  HKDF-SHA512 with any of AES-128-GCM, AES-256-GCM and ChaCha20-Poly1305. The export-only AEAD
  and unknown identifiers are still refused.
- The throwaway key (decision 3) is unchanged.

`Surl.Cryptography.Hpke` references `Surl.Cryptography.Curve448` for X448 (ADR-0002 decision
3's table). NIST ECDH is the base class library's; the public point of a NIST private key is
computed by hand in the HPKE library, because not every platform imports a private key without
it. That arithmetic is not constant-time and runs once, when the key is loaded.

### Amendment 2 (2026-12-31, BL-3137): how the outcome is known

Decided by Claude under Stewart's delegation. `TlsSession.EchOutcome` and `EchOuterServerName` carry
decision 9. `SslStream` does not show a ClientHello's extensions, so `ServerTlsHandshake` now reads the
first record of every handshake but a TLS-SRP one, with or without keys, and replays it to `SslStream`;
a keyless listener therefore reports a GREASE offer as rejected on every platform. The handshake note
of an implicit TLS listener ends `, ECH accepted, outer name <name>` or `, ECH rejected`, and is
unchanged when no offer was seen. QUIC sessions report it too (Amendment 4).

### Amendment 3 (2026-12-31, BL-3136): QUIC listeners serve ECH, and what curl shows over QUIC

Decided by Claude under Stewart's delegation. Decision 8's QUIC listeners are built: the keys go with the QUIC
certificate to the HTTP/3, WebTransport, MASQUE and DNS over QUIC servers, and through
`QuicServerConnectionOptions.EchKeys` to the handshake.

Measured on Windows with the static 8.21.0 build against `surl --http3`
(`UpstreamCurlUsesEncryptedClientHelloOverQuicWithSurlTests`): `--http3-only --ech hard` with the served list exits 0
over HTTP/3, and `--ech grease` exits 0. Over QUIC curl writes no `ECH: result` line, and a stale list with `--ech hard
-k` exits 60 (`SSL peer certificate or SSH remote key was not OK`), not the 101 it exits over TCP. So the accepted offer
is shown by curl receiving the file with `--ech hard` against a certificate that does not name the public name. No other
platform's build has been measured over QUIC.

### Amendment 4 (2026-12-31, BL-3210): the outcome on QUIC sessions

Decided by Claude under Stewart's delegation. `TlsServerHandshake` says whether the first ClientHello carried
`encrypted_client_hello`, whether it was opened, and the outer SNI of an accepted offer; `QuicServerConnection` and
`QuicApplicationConnection` turn that into the outcome, and the HTTP/3, WebTransport and MASQUE servers put it on their
`TlsSession`. As over TCP, an offer to a server holding no keys is rejected.
