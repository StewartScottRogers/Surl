# Surl.Protocol.Rtsp.UnitLibrary

Phase 5, built. What it answers, and what pinned upstream curl has proven against it, is in
`Documentation/Product/Product-Overview.md`, "Built for Phase 5: LDAP, SMB and RTSP", and its
terms are in `Documentation/Wiki/Glossary.md`, section "LDAP, SMB and RTSP".

The RTSP server (RFC 2326): the requests upstream libcurl's `CURLOPT_RTSP_REQUEST` sends -
`OPTIONS`, `DESCRIBE`, `ANNOUNCE`, `SETUP`, `PLAY`, `PAUSE`, `TEARDOWN`,
`GET_PARAMETER`, `SET_PARAMETER`, `RECORD` - and interleaved RTP. The `curl` tool has no
option that chooses the request: it sends only `OPTIONS *`. How every request is answered
is decided in ADR-0074.

**URL schemes answered:** `rtsp`

What exists (BL-313 to BL-316, ADR-0074 decisions 1 to 7 and 8's head limits, session and
recording rows):

- `RtspProtocolServer` - the `IConnectionProtocolServer` and `IConnectionRefusalWriter` (`503`
  with no `CSeq`). Takes the `IAuthenticationPolicy` and starts one `IHttpAuthenticationSession`
  per connection with its `TlsSession` (none for `rtsp://`). Reads RTSP/1.0 heads with
  `Surl.HttpMessage`'s `HttpConnectionReader` for `HttpMessageProtocol.Rtsp10`, one after
  another on the connection; after the first head, a next byte of `$` (seen with the reader's
  `PeekByteAsync`) is an interleaved frame the client sent, handed to the responder instead.
- `RtspRequestResponder` - judges each request in ADR-0074 decision 2's order, the login
  (decision 7: `401` with the session's `WWW-Authenticate` values, or `403`, both keeping the
  connection) included, and answers `OPTIONS` (`Public`, all ten methods) and `DESCRIBE` (an
  SDP of the content-store file). `RtspRequestResponder.Sessions.cs` answers `SETUP`, `PLAY`,
  `PAUSE`, `TEARDOWN`, `GET_PARAMETER` and `SET_PARAMETER` (decision 5) and streams a playing
  session's frames between requests (`StreamUntilARequestArrivesAsync`, called by the server
  before each head is read). `RtspRequestResponder.Uploads.cs` answers `ANNOUNCE` (its body
  read straight into a `ContentUploadSession` of `<path>.sdp` and committed) and `RECORD`
  (the session's upload opened by the first, resumed after `PAUSE`, committed by `TEARDOWN`),
  and reads each frame a client sends, appending a recording session's RTP payloads
  (decision 6). `SETUP` with `mode=record` is `403` without `--allow-uploads`.
- `RtspSession` - the connection's one session: ID, presentation, transport, playing and
  recording state, the recording's upload, position, sequence numbers and timestamps, the
  60-second timeout (checked as each request arrives; not while playing or recording). Ending
  it any way but `TEARDOWN` discards a recording. `TEARDOWN` leaves the ended ID the
  connection's: a request naming it is served as session-less, and a `SETUP` naming it takes the
  ID (ADR-0074 Amendment 1). `RtspTransport` - the `Transport` alternative taken, or why none is (`461`).
  `RtspInterleavedFrame` - the `$` frames: RTP packets and the closing RTCP sender report and
  `BYE`, and where a received RTP packet's payload lies (`RtpPayload`).
- `RtspRequestResponder.Faults.cs` - a fault rule's chosen error (ADR-0134 decision 2): asked through
  `Surl.HttpMessage`'s `HttpCommandFaults` once the login lets a request in, before the method's own
  checks, and answered as a refusal that keeps the connection. A chosen `401` sends the session's
  `CreateChallenges` values as `WWW-Authenticate` fields, in order (RFC 9110 section 11.6.1; ADR-0134
  Amendment 2), in place of the let-in verdict's values, which are at most a login success token, never
  a challenge; when the session offers none, it goes without one and the exchange log notes that. Every
  other chosen status, `407` included, keeps the verdict's values and gains no challenge.
- `RtspSessionDescription` - decision 4's SDP; `RtspStatus` - the statuses and their reason
  phrases; `RtspUnreadRequestDrainer` - the lingering close after a closing refusal.

Choices BL-315 made inside decision 5 (recorded in the task; BL-338 folds them into ADR-0074):
a client that half-closes while a session plays is streamed the rest before the connection
closes; a `SETUP` naming the session for another presentation is `455`; `PLAY` while playing
carries on from the current position; refusals of a request naming the live session name it
back; the sender report's RTP timestamp is the last packet's, its counts the session's.

Choices BL-316 made inside decision 6 (recorded in the task; BL-339 folds them into ADR-0074):
a `SETUP` naming the session cannot change whether it plays or records (`455`); a path the
store refuses outright is `403` for `ANNOUNCE` and `SETUP` to record; a `TEARDOWN` whose commit
the store refuses is `403`, the session still ended and the recording gone; an `ANNOUNCE` past
the store's own upload limit is `403`; a session does not time out while recording; frames are
told from heads only after the first head, so a frame first on the connection is a bad head
(`400`).

Every presentation path is looked up with `ContentStore.MapRequestPathForCaller`: the caller is
the account the request's verdict names (an empty or absent one is anonymous) on the exchange's
`Scheme`, and an `ANNOUNCE`'s upload, opened before its body is read, uses the first verdict's
account. A share the caller may not read answers as a missing path (`404` for `DESCRIBE` and a
`SETUP` to play); a write in a share it may only read is the `403` every upload the store does not
permit gets (`ANNOUNCE`, `RECORD`), per ADR-0102 decisions 2.2 and 2.3. A session keeps the mapping
its first `SETUP` made, so `PLAY`, `RECORD` and `TEARDOWN` are judged against that request's caller.

`RtspUpstreamTestCaseServer`, `RtspUpstreamTestCaseReplies` and
`RtspUpstreamTestCaseRecordingConnection` (BL-3199) are a separate test seam, never composed by
`surl`: upstream test cases' RTSP server half, which answers as upstream's `rtspd.c` does - the
case's `<data>` or `<dataNUM>` verbatim, `swsbounce` and `swsclose` honoured - reading requests
with the same head reader, and sending the interleaved frames of the case's `rtp:` server commands after
their part's reply (BL-3204).

The random source is the exchange's `ExchangeContext.Identifiers` (BL-2537), seeded under `--random-seed`; a test may inject a `RandomNumberGenerator`; the
two-argument constructor injects none.

`Protocols/Http/Surl.Protocol.Rtsp.UnitTests/Fixtures` holds the `OPTIONS` exchanges recorded from the pinned
`curl` tool and the `DESCRIBE`, `SETUP`-`PLAY`-`TEARDOWN` and `ANNOUNCE`-`RECORD` exchanges
recorded from the pinned `libcurl-4.dll` (ADR-0074 Amendment 1), with the response bytes each
accepted; its README says how each was recorded.

`UpstreamCurlTalksToSurlOverRtspTests` (the tool) and `PinnedLibcurlTalksToSurlOverRtspTests`
(the pinned `libcurl-4.dll`, Windows only) in `Surl.Conformance.UnitTests` prove the server
against ADR-0074 decision 11 and Amendment 1. NTLM and Negotiate over RTSP have no case there.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Content.UnitLibrary` and
`Surl.HttpMessage.UnitLibrary` (ADR-0070), horizontal libraries in ADR-0002 decision 3's table,
as later ADRs amend it - nothing else. Referencing another protocol server is a build break, and
`Surl.Protocol.Abstractions.UnitTests` fails if one appears.

Never construct a `Socket`, `TcpListener`, `UdpClient`, `SslStream` or `HttpListener`
here. The server receives its transport from the listener seam in
`Surl.Protocol.Abstractions`, so the tests in the matching `.UnitTests` project can drive
it with request bytes measured from pinned upstream curl, with no network.

Expected bytes come from a build pinned in `UpstreamCurlBuilds.json`, measured with
`Record-CurlExchange.ps1`, and never from the Curl port (ADR-0003).

- ANNOUNCE and the TEARDOWN that commits a recording answer `503 Service Unavailable` when an out-of-space fault rule refuses the commit (BL-2566, ADR-0129 amendment 3; pinned libcurl 8.21.0 completes it with status 503), and `403` for any other refused commit.
