# ADR-0203 — A custom protocol server declares implicit TLS

- **Status:** Accepted
- **Date:** 2026-12-10
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2540, from the
  stand-in fitness audit's gap G7.
- **Builds on:** [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decision 2 (a test's own protocol servers).

## Context

Confirmed from the code on 2026-12-10: `SurlProtocolServer` carried `Scheme`, `Create` and `FitsErrorReply` only.
`CustomProtocolServers.ReadListenUrl` built each custom `ListenUrl` with the default `IsImplicitTls`, which is
`TlsSchemes.IsImplicitTls(Scheme)`, a fixed list of built-in schemes, so a custom `echos` was always plain text.
`ServerTlsComposition` (certificate required, TLS composed) and the serving engine (handshake before the server sees the
connection) both already read the per-listen-URL `ListenUrl.IsImplicitTls`, so no change was needed there.

## Decision

1. `SurlProtocolServer` gains `IsImplicitTls { get; init; }`, default false (configuration only grows; defaults keep
   today's behaviour).
2. `CustomProtocolServers` marks each listen URL of a declaring server `IsImplicitTls = true`. The existing machinery
   then requires a certificate (`(58)` without `SelfSigned` or `--cert`, secure by default) and secures the connection.
3. Upgrade-in-place schemes are not declared: a custom server doing STARTTLS handles it on the stream itself.
4. The "add only" rule is unchanged: a built-in scheme is still refused, so the declaration cannot change a built-in's TLS.
