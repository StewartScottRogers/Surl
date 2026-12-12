# The HTTP/3 client Initial fixture (BL-383, moved here by BL-2894)

`h3-client-initial/static-8.21.0-win.datagrams.bin` holds the four Initial datagrams the
stunnel/static-curl 8.21.0 build for Windows (SHA-256
`589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648`, pinned in
`UpstreamCurlBuilds.json`) sent with `--http3-only`, recorded on 2026-11-04 by
`Record-CurlExchange.ps1 -QuicInitial` (BL-363; ADR-0082 "Measured"), each prefixed with its
two-byte big-endian length. It is a byte-for-byte copy of
`Surl.Quic.UnitTests/Fixtures/ClientInitial/static-8.21.0-win.datagrams.bin`.

`Http3TestQuicClient` starts every connection from it, with its own x25519 key share in place of
curl's. The HTTP/3 frames the tests send after the handshake are written from RFC 9114 and RFC 9204:
the recorder answers nothing, so no curl has yet sent a request stream to Surl.

The test projects that replay it (`Surl.Protocol.Http.UnitTests`, `Surl.Composition.UnitTests`,
`Surl.Extended.Protocol.WebTransport.UnitTests`, `Surl.Extended.Protocol.DnsQuery.UnitTests`,
`Surl.Extended.Protocol.Masque.UnitTests`) embed this one file by path.
