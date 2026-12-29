# ADR-0208 — A served certificate chain leaves no intermediate in the user's store

- **Status:** Accepted; amended by [ADR-0238](ADR-0238-surl-marks-the-intermediates-it-adds-to-the-user-store-and-takes-out-what-a-forced-end-left.md)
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
3. Many starts in one process leave nothing behind, because the last settings object to end removes what was added. Stale
   intermediates already piled up by older builds of Surl still crowd the store; clearing them is the user's, and the
   message names the file and carries .NET's reason.

## Consequences

- Instances in one process share a count. `IntermediateStoreLeases` (public, injected, never static; safe between threads)
  counts, for each intermediate thumbprint, the settings that put it into the store. The first settings to serve an
  intermediate the store lacked leases it at one, a later one joins the count, and `Dispose` removes the entry only when
  the count returns to zero. An intermediate the store already held, and no lease counts, is the user's and is never
  touched. `SurlServerCompositionSeams.IntermediateStoreLeases` carries it into `ServerTlsComposition.Compose`; `surl`
  leaves it `null` (one start, so a count of its own), and `Surl.Api` gives every server it starts through
  `SurlServerHostSeams.Production` the one instance that record holds, so parallel tests serving one chain never remove
  what another still serves.
- Remaining limit: two `surl` processes (or two hosts that do not share the instance) serving one chain share the store
  entry by thumbprint with no count between them. The first to end removes it, and the survivor then sends only its
  leaf: a client that needs the intermediate fetches it by AIA or fails. Distinct chains, as test suites generate, are
  unaffected.
- Stale entries from older builds stay. The Surly book's machine already holds 37 `CN=Test Intermediate` copies; they
  still make `Create` fail, now as `(58) Could not load the server certificate: <--cert file>: An unknown chain
  building error occurred` instead of a crash. The user clears them in PowerShell, by subject, naming the chain's
  intermediate: `Get-ChildItem Cert:\CurrentUser\CA | Where-Object Subject -eq 'CN=Test Intermediate' | Remove-Item`.
  The message does not carry that line: it would put a Windows path in text a platform-neutral test pins.
- Linux and macOS never touch the store (`UserIntermediateStores.For(isWindows: false)` holds everything and removes
  nothing).
- Tests: `ServerTlsSettingsTests` (a fake store: removed and kept; two settings on one chain, removed only by the last; the failure path; a Windows-only test that finds the
  intermediate in `Cert:\CurrentUser\CA` while serving and not after `Dispose`, removing it in its cleanup either way) and
  `ServerTlsCompositionTests` (a throwing context factory ends `(58)` naming the `--cert` file).
