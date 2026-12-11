# ADR-0208 — A served certificate chain leaves no intermediate in the user's store

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2608. Decided by
  Claude under Stewart's delegation.
- **Builds on:** [ADR-0010](ADR-0010-the-server-side-tls-contract.md) (server-side TLS, section 6: the PKCS#12 re-import) and
  [ADR-0020](ADR-0020-how-surl-composes-https.md)'s exit codes: a certificate Surl cannot use is `SurlExitCode.CertificateProblem` (58).
- **Judged by:** .NET 10's behaviour, measured on this machine (below). No curl exchange is involved: this is a
  start-up failure of Surl itself (ADR-0003 is untouched; nothing here cites the Curl port).

## Context

The Surly book reported (its request list, item 20) that on Windows every start of HTTPS with a chain file left the
chain's intermediate in `Cert:\CurrentUser\CA`, and that once dozens of same-named intermediates had piled up
(37 named `CN=Test Intermediate`), `SslStreamCertificateContext.Create(servingCertificate, intermediates, offline: true)`
threw `CryptographicException: An unknown chain building error occurred` from the `ServerTlsSettings` constructor.
Nothing caught it, so the process ended with 0xE0434352.

How `Create` comes to write to the store. .NET's Windows implementation of `SslStreamCertificateContext` builds the
chain, and because Schannel finds the intermediates it sends only in a certificate store, it adds each intermediate to
the current user's `CA` (intermediate) store and never removes it. Measured with a throwaway program on .NET 10 on
Windows 11 (a generated root, intermediate and leaf; the leaf re-imported from PKCS#12 with the default key set, as
`ServerCertificateImport` does):

1. Before `Create`, the intermediate's thumbprint was not in `Cert:\CurrentUser\CA`; after it, it was (count 0 then 1).
2. With the intermediate removed from the store right after `Create`, a handshake sent only the leaf (the client's
   chain had 1 element); with it left there, the handshake sent leaf and intermediate (2 elements). So the entry must
   stay while the context serves.

## Decision

1. **Remedy taken: never leave a served intermediate in the user's store.** The other remedy, building the context so
   that a crowded store cannot stop it, is not available: the chain engine runs inside `Create`, and no option of it
   avoids the store on Windows. Removing right after `Create` is not available either (measurement 2).
   So `ServerTlsSettings` asks the store (`IUserIntermediateStore`; the real one is the current user's `CA` store, used
   only on Windows) before `Create` which intermediates it does not hold, and `Dispose` removes exactly those. An
   intermediate the user already had stays. If `Create` throws, the same ones are removed at once and the exception
   propagates, so a failed start leaves nothing either.
2. **A failure to build the context is a certificate problem, not a crash.** `ServerTlsComposition` catches the
   `CryptographicException` from `CreateSettings` for a `--cert` file, disposes the loaded certificate and throws
   `TlsFileLoadException(ServerCertificateUnusable, "<--cert file>: <reason>")`, which `DescribeTlsFileFailure`
   already turns into `(58) Could not load the server certificate: <file>: <reason>`. The context factory is a seam
   (`ServerTlsSettings`' and `ServerTlsComposition.Compose`'s optional `createCertificateContext`), so a test
   proves the exit without a real store.
3. Many starts in one process leave nothing behind, because each settings object removes what it added. Stale
   intermediates already piled up by older builds of Surl still crowd the store; clearing them is the user's, and the
   message names the file and carries .NET's reason.

## Consequences

- Known limit: two instances serving the same chain at once share one store entry by thumbprint. The one that started
  second finds it held and removes nothing; the first to dispose removes it, so the other then sends only its leaf
  until it ends (a client that needs the intermediate fetches it by AIA or fails). Sharing it by a reference count would
  need state shared between instances, which the stand-in rules forbid; distinct chains, as test suites generate, are
  unaffected. Recorded as the cost of the choice.
- Linux and macOS never touch the store (`UserIntermediateStores.For(isWindows: false)` holds everything and removes
  nothing).
- Tests: `ServerTlsSettingsTests` (a fake store: removed and kept; the failure path; a Windows-only test that finds the
  intermediate in `Cert:\CurrentUser\CA` while serving and not after `Dispose`, removing it in its cleanup either way) and
  `ServerTlsCompositionTests` (a throwing context factory ends `(58)` naming the `--cert` file).
