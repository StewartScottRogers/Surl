# ADR-0238 — Surl marks the intermediates it adds to the user's store, and takes out what a forced end left

- **Status:** Accepted
- **Date:** 2026-12-29
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-29, in BL-3077. Decided by
  Claude under Stewart's delegation.
- **Amends:** [ADR-0208](ADR-0208-a-served-certificate-chain-leaves-no-intermediate-in-the-user-store.md): who adds the
  entry, what may be removed, when, and its remaining limit of two processes serving one chain.
- **Judged by:** .NET 10's and Windows 11's behaviour, measured on this machine (below), and upstream curl 8.21.0
  completing against `surl`. Nothing here cites the Curl port (ADR-0003).

## Context

The Surly book reported (2026-12-29, against 0.4.0-preview.38) that ending `surl` by force leaves a served chain's
intermediate in `Cert:\CurrentUser\CA`. ADR-0208 removes it on `Dispose` only, which a forced end never runs, and test
runners end servers by force as a matter of course.

## Measurements

.NET 10.0.405 on Windows 11, not elevated, with a generated root, intermediate and leaf for each case. "Sent" is read
from the client's `X509Chain.ChainPolicy.ExtraStore`, which holds what the server sent; TLS 1.2 and TLS 1.3 agreed
except where said.

| Case | Intermediate sent |
| --- | --- |
| `SslStreamCertificateContext.Create`, entry left in the store | yes |
| Entry removed before the first handshake | no |
| Entry removed after the first handshake, same options | yes |
| Entry removed after a TLS 1.2 handshake, then a handshake with other protocols | no |
| `ServerCertificate` alone, the leaf's own PKCS#12 store holding the intermediate | no |
| `Create` without additional certificates, the same leaf | no |
| Entry removed, another process serving the same leaf | no |
| Surl adds the entry itself, with a friendly name, before `Create` | yes, and the entry keeps the name |

And of the store entry's friendly name: another process reads it; it can be changed in place; 10,000 characters are
kept. A user adding the same certificate again (`certutil -user -addstore`, with and without `-f`,
`Import-Certificate`, `X509Store.Add`) writes nothing at all: the registry value and its last write time are
unchanged, and the name stays. Adding it with a different friendly name replaces the name.

.NET's own source (`SslStreamCertificateContext.Windows.cs`, release/10.0) says the rest: it adds only when the chain
cannot be built without help, and it tries `LocalMachine\CA` before `CurrentUser\CA`, so an elevated process writes
the machine's store, which ADR-0208 did not clear.

## Decision

1. **The user's store cannot be avoided, so the entry itself is the record.** Schannel takes intermediates from system
   stores, not from the leaf's own store (it has a flag for that, `SCH_CRED_MEMORY_STORE_CERT`, which `SslStream` does
   not set). Removing after the first handshake works only while .NET keeps the same credential handle, which is an
   internal cache keyed on the protocol set and others, so it is not relied on. Replacing `SslStream` for TLS 1.2 with
   certificates on Windows would be a second TLS server, or SSPI by hand, for a tidiness problem.
2. **Surl adds the intermediates itself**, before `Create`, each with the friendly name
   `Surl served intermediate, in use by <process id>/<start time>/<leases id> ...`. `Create` then finds them and adds
   nothing, so no moment exists at which an entry of Surl's is unmarked, and nothing goes to `LocalMachine\CA`.
3. **Surl removes only an entry with that name, and only when no owner it names is running.** An owner is one
   `IntermediateStoreLeases`: its process's id and start time (an id is given out again), and an id of its own. A
   process that cannot be asked counts as running.
4. **When.** At the last dispose, as before; and at every start of a server with a chain, for entries whose owners have
   all ended, whichever chain they were for. So a forced end leaves the entry until that next start.
5. **Two processes serving one chain** are both named, so neither takes it from the other. ADR-0208's limit is gone.
6. **A named mutex**, `Surl.ServedIntermediateCertificates`, for this user in every session, is held around each read
   and change. A holder ended by force abandons it and the next waiter gets it. If it cannot be had within 30 seconds,
   or the store cannot be read or written, Surl leaves the store alone and the server still starts; `Create` then
   does what it did before, and what it adds carries no name and stays.
7. **No record file**, so nothing grows, is corrupted or needs a data directory; each rewrite of a name drops ended
   owners. Linux and macOS touch no store (their store is never locked).

## Consequences

- A forced end leaves the entry, and the next start of a server with a chain, of the same or another chain, removes it
  (or takes it over while serving it). A machine that never starts one again keeps it.
- A certificate the store held without Surl's name is never renamed or removed. **One limit:** a user who adds the very
  certificate Surl's entry already holds, in a way that writes nothing (measured above), leaves no trace for anything
  to see, and Surl removes the entry when its owners have ended. Adding it again afterwards, or with a friendly name,
  keeps it.
- Entries left by 0.4.0-preview.38 and earlier carry no name and stay; the user removes them. An older `surl` serving
  a chain beside this one still removes what it added itself.
- A chain file's root is added with its intermediates (to `CA`, which trusts nothing) for as long as it is served.
- Tests: `IntermediateStoreLeasesTests` (the rules, over a fake store), `ServedIntermediateMarkTests`,
  `ServedIntermediateOwnerTests`, `CurrentUserIntermediateStoreTests` (the real store and mutex, Windows) and
  `ForceEndedServerTests` (Integration, Windows: a second process serves a chain over TLS 1.2 and 1.3, is killed, and
  the next start takes the entry out).
- Measured end to end with `surl` and upstream curl 8.21.0 (the pinned static OpenSSL build, `--cacert` the root
  only): two certificates sent over TLS 1.2 and 1.3; after `Stop-Process -Force` the entry stayed and the next start
  with another chain removed it; after `taskkill /F` of one of two `surl`s on one chain the other still sent both.
