namespace Surl.Cli.Help;

internal static partial class AiHelpProse
{
    /// <summary>The <c>rtsp</c> topic's <c>About</c> paragraphs.</summary>
    private static IReadOnlyList<string> RtspAbout =>
    [
        "The RTSP server (RFC 2326) answers the ten requests upstream libcurl's `CURLOPT_RTSP_REQUEST` sends: `OPTIONS`, `DESCRIBE`, `ANNOUNCE`, `SETUP`, `PLAY`, `PAUSE`, `TEARDOWN`, `GET_PARAMETER`, `SET_PARAMETER` and `RECORD`. The `curl` tool has no option that chooses the request and sends only `OPTIONS *`: `curl rtsp://127.0.0.1:<port>/` is answered `RTSP/1.0 200 OK` with a `Public` field naming all ten, and exits 0.",
        "Every file in the served root is a presentation of one stream whose RTP payloads are the file's bytes, in order. `DESCRIBE` answers its SDP description (`application/sdp`, one `m=application` stream of payload type 96), and `PLAY` streams it in RTP packets of 1400 payload bytes, then an RTCP sender report and `BYE`. A path that is missing, hidden or a directory is `404 Not Found`; RTSP has no listings.",
        "Only interleaved TCP transport is served: `SETUP` takes the first unicast `RTP/AVP/TCP` alternative of its `Transport` field and answers `461 Unsupported Transport` when there is none, so RTP over UDP and multicast are refused. A connection holds at most one session, ended by `TEARDOWN`, by the connection ending, or by 60 seconds without a request while it neither plays nor records.",
        "`ANNOUNCE <path>` stores its body as `<path>.sdp`, and `SETUP` with `mode=record` then `RECORD` store the RTP payloads the client sends at `<path>`, committed by `TEARDOWN` and deleted when the session ends any other way. Both are uploads: refused `403 Forbidden` without `--allow-uploads`, and a body past `--max-filesize` is answered `413` or the recording deleted.",
        "Requests are judged as HTTP requests are (see the auth topic): while `rtsp` has never had an account to log in to, a read needs no login; once it has had one every request needs one, `OPTIONS` included, even after the last is removed through `--control`, until a reset or restore returns a state in which it never had one. An upload always needs a login unless `--allow-anonymous` is given. A `401` offers Digest, which curl answers on the same connection (`curl --digest -u user:password`); Basic and Bearer are refused `403 Forbidden` unchecked unless `--allow-plaintext-auth` is given. curl has no `rtsps`, so RTSP is always plain text.",
        "A request head is bounded by `--max-request-head` and `--head-timeout`, answered `431` and `408` and then closed, as the HTTP server answers them, and a connection past `--max-connections` is answered `RTSP/1.0 503 Service Unavailable`.",
    ];
}
