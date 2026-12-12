# ADR-0228 - One shared test project holds the QUIC and HTTP/3 test client

- **Status:** Accepted
- **Date:** 2026-12-12
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-12, in BL-2894.
- **Builds on:** [ADR-0079](ADR-0079-projects-are-grouped-in-category-folders.md) (layout), [ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md)
  (the recorded Initials the client starts from), [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (Surl as a test stand-in).
- **Oracle:** none: this moves test code and adds no behaviour. The recorded Initials stay those pinned upstream curl 8.21.0 sent.

## Context

`Surl.Api` and `surl-mcp` tests could not speak QUIC, because the only QUIC clients were test classes in test projects: the
client in `Surl.Http3.UnitTests`, compiled by link into `Surl.Protocol.Http.UnitTests`, `Surl.Extended.Protocol.WebTransport.UnitTests`
and `Surl.Extended.Protocol.Masque.UnitTests`, and copies in `Surl.Composition.UnitTests`, `Surl.Quic.UnitTests` and
`Surl.Extended.Protocol.DnsQuery.UnitTests`. BL-2801 needs one to send CONNECT-UDP to the `masque://` proxy started through the
Api and Mcp hosts.

## Decisions

1. **One project, `Surl.Http3.TestClient.UnitTests`, in `Protocols/Http/`** beside `Surl.Http3.UnitLibrary`, which it serves. It holds
   `Http3TestQuicClient`, `Http3TestResponse`, `IMovableClock`, `UnitTestQuicClient`, `UnitTestTls13Client`, the recorded-Initial
   fixture (`Fixtures/h3-client-initial`, with its provenance README) and the tests of the client's own frame reader. No new
   category folder is needed.
2. **The name ends in `UnitTests`.** `Directory.Build.props` decides what a test project is by that suffix: it is then exempt from the
   ahead-of-time analyzers and the documentation requirement, may use `MSTest` (its `Assert` is in the client) and is never packed.
   A name ending `.UnitLibrary` would make it a production project, which it is not.
3. **Its types are public** so other test projects reference it instead of linking its source, and `Surl.Http3.UnitLibrary` makes its
   internals visible to it (it writes frames with `Http3FrameWriter`).
4. **Protocol isolation is untouched.** `ProtocolIsolationTests` judge protocol servers and horizontal libraries; a test project may
   reference several servers' libraries, and this one references only `Surl.Http3.UnitLibrary` (and through it Quic, Qpack, Hpack,
   Tls13 and the abstractions).
5. **Fixture.** The Initial datagrams moved from `Surl.Protocol.Http.UnitTests/Fixtures` here; the test projects that replay them embed
   this one file by path.
6. **Nesting.** `Http3TestQuicClient.Tunnel` carries the client's datagrams somewhere other than its `Flow`, and `Serve` takes the flow
   the server reads, so a test runs a second QUIC connection inside CONNECT-UDP datagrams (`MasqueNestedQuicTests`).

## Not moved

`Surl.Quic.UnitTests`' client (it uses `Surl.Quic`'s internals), `Surl.Composition.UnitTests`' `CompositionHttp3QuicClient` and
`Surl.Extended.Protocol.DnsQuery.UnitTests`' client keep their own code. `Surl.Composition.UnitTests` links `UnitTestQuicClient` and
`UnitTestTls13Client` from the new project's folder.