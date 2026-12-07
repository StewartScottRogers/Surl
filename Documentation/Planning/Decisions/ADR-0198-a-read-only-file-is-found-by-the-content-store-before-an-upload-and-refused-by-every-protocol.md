# ADR-0198 — A read-only file is found by the content store before an upload and refused by every protocol

- **Status:** Accepted
- **Date:** 2026-12-03
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-03,
  in BL-2320.
- **Amends:** [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) section 5 (uploads through
  a temporary file); [ADR-0052](ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md)
  decisions 7 and 8 (its Amendment 2);
  [ADR-0054](ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md) decisions 7,
  9 and 10 (its Amendment 2);
  [ADR-0013](ADR-0013-how-the-tftp-server-answers.md) (writes);
  [ADR-0081](ADR-0081-how-surl-serves-http-2.md) and
  [ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md) (a stream whose handler throws);
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 3 and
  7, and [ADR-0161](ADR-0161-which-tools-surl-mcp-adds-to-delete-a-file-and-remove-an-account-and-why-it-adds-no-clear-faults.md)
  (new test controls on the three hosts).

This record decides. Nothing in it is built when it is accepted; BL-2321 to BL-2336 build and
measure it.

## Context

The conformance audit of 2026-12-03 (HEAD a5f4b331f) uploaded over every file protocol to a file
with the Windows read-only attribute set:

| Protocol | Surl at a5f4b331f | curl 8.21.0 |
| --- | --- | --- |
| SFTP | `OPEN` answered `HANDLE`; `CLOSE` answered `SSH_FX_FAILURE` | exit 0, file unchanged (false success) |
| SCP | refuses only after taking the data | exit 0 or a late failure |
| HTTP/1.1 `PUT` | connection reset (the server threw `UnauthorizedAccessException`) | exit 56 |
| HTTP/2, HTTP/3 `PUT` | stream never answered | hangs |
| FTP `STOR` | `150`, data connection reset, `451` | exit 18 |
| TFTP `WRQ` | `OACK`, `DATA 1` taken, then no `ERROR` | exit 28 |
| SMB open for writing | connection reset | exit 56 |

The shared cause: `ContentStore` never asks whether the target may be written. It writes a
temporary dot-file beside the target, and only the rename over it
(`IContentFileSystem.MoveFileReplacing`, `File.Move(..., overwrite: true)` in
`DiskContentFileSystem`) throws on Windows. On Linux and macOS a rename over a file with no write
permission, in a writable directory, succeeds, so the same upload is accepted there.

Measured on Windows with .NET 10 on 2026-12-03, on a file with the read-only attribute:
`File.Move` over it and `File.Delete` of it throw `UnauthorizedAccessException`; reading it,
renaming it elsewhere and `File.SetLastWriteTimeUtc` on it succeed.

As a stand-in, Surl must also let a test make such a file, in memory too, to prove its client
handles a refused upload. No member of `ContentStore.Control.cs` or `SurlServerFiles` can.

## Decision

### 1. What "read-only" means

Only a **file** is ever read-only. A directory, a missing path and a share are not.

| File system | A file is read-only when |
| --- | --- |
| `DiskContentFileSystem` on Windows | it has `FileAttributes.ReadOnly` |
| `DiskContentFileSystem` on Linux and macOS | `File.GetUnixFileMode` has no `UnixFileMode.UserWrite` |
| `InMemoryContentFileSystem` | its per-file flag is set (off for every new file) |

On Linux and macOS the owner-write bit alone decides. It is not an access check: group bits,
ACLs, ownership and running as root change nothing, so the same tree gets the same answer
whoever runs surl.

`IContentFileSystem` gains two members, each with a default, so no other implementer breaks:

- `bool IsReadOnlyFile(string path)`, default `false`; `false` for a directory or nothing.
- `void SetFileReadOnly(string path, bool isReadOnly)`, default throws `NotSupportedException`.
  On Windows it sets or clears the attribute. On Linux and macOS marking removes the user, group
  and other write bits; unmarking adds the user write bit only. In memory it sets the flag, and
  throws `FileNotFoundException` when no file is there.

`InMemoryContentFileSystem` records and reports the flag; it does not itself refuse a delete or a
rename. The rule is enforced by `ContentStore`, once, on every platform. The flag travels with the
file through a rename and a directory rename, as an attribute does on disk.

The other refusals stay exactly what they are today: `--allow-uploads` off, a `readonly` share,
share access that grants only reading, a hidden or `.surl` path, and a share the caller may not
read (ADR-0194).

### 2. What the content store refuses

A read-only file is not replaced, appended to, resized or deleted by a peer. Every refusal is the
existing `NotPermitted` member of `ContentUploadResult`, `ContentUploadOpeningResult` or
`ContentChangeResult`. No member is added: every caller of the store, the extended servers
included, already answers `NotPermitted` as its protocol's "not permitted", and a new member would
change each of those switches to say the same thing to the peer.

| Operation on a read-only file | Result | When |
| --- | --- | --- |
| `OpenUploadAsync`, for any `ContentUploadOpening` that would otherwise answer `Opened` | `NotPermitted`, no session | before a temporary file is created |
| `OpenUploadAsync` whose opening refuses an existing file | `Exists`, as today | the existing check comes first |
| `WriteUploadAsync`, `AppendUploadAsync` | `NotPermitted` | before a temporary file is created, a byte is read or the fault plan is asked |
| `ContentUploadSession.CommitAsync`, file marked since the open | `NotPermitted`; temporary file deleted, target unchanged | asked again at commit, before the out-of-space fault |
| `WriteUploadAsync`, `AppendUploadAsync`, file marked while the bytes arrived | `NotPermitted`; temporary file deleted | asked again before the rename |
| `DeleteFile` | `NotPermitted` | on every platform |
| `RenameEntry` onto it | `NotPermitted` | on every platform |
| `RenameEntryWithoutReplacing` onto it | `Exists`, as for any file | unchanged |
| renaming it, or a directory holding it | allowed; it stays read-only | unchanged |
| `SetLastWriteTime`, reading, listing | allowed | unchanged |

An `UnauthorizedAccessException` thrown **by the file-system seam** while an upload is staged or
committed (creating the temporary file, copying the target's bytes into it, or renaming it over
the target) is returned as `NotPermitted`, from `OpenUploadAsync`, `WriteUploadAsync`,
`AppendUploadAsync` and `CommitAsync` alike, after the temporary file is deleted. One thrown by
the caller's source stream is not caught. Every `IOException`, and every other exception, goes on
as today. A refused or failed upload publishes no `StoreChange`.

`ContentStore` gains the query a protocol asks before it answers:

`public bool IsReadOnlyFile(ContentPathMapping mapping)`

It is `true` when a file the store would serve is at the mapped location and the file system
reports it read-only, and `false` otherwise: a writable file, a directory, nothing, a hidden or
`.surl` path, a file asked for with a trailing `/`, and a refused mapping (it does not throw). It
says nothing about `--allow-uploads` or share access.

### 3. What each protocol answers

For an upload to a read-only file, with `--allow-uploads` and share access otherwise permitting it:

| Protocol | Reply, and when | curl 8.21.0 exit | Evidence for the exit code |
| --- | --- | --- | --- |
| SFTP | `OPEN` with `WRITE`: `SSH_FXP_STATUS` `SSH_FX_PERMISSION_DENIED` (3) `Permission denied`; no handle | 9 | measured for the same status with uploads off (`UpstreamCurlTransfersFilesWithSurlOverSftpTests`); `lib/vssh/libssh2.c` `sftp_libssh2_error_to_CURLE`; BL-2335 confirms the read-only case |
| SCP | the `C` line answered `\x01scp: <path>: Permission denied\n` in place of `\0`; no file byte read | 25 | measured for the same reply with uploads off (`UpstreamCurlTransfersFilesWithSurlOverScpTests`); BL-2335 confirms |
| HTTP/1.1 `PUT` | `403 Forbidden`, in every byte the existing not-permitted `PUT` (ADR-0133 decision 2), and as it does with the body, `Expect: 100-continue` and a login bound to the body | 0; 22 with `--fail` | measured, canned `403`, reference build, 2026-12-03 |
| HTTP/2 `PUT` | `:status 403` on the stream, the same answer | 0 | measured, canned `403`, static build, 2026-12-03 |
| HTTP/3 `PUT` | `:status 403` on the request stream, the same answer | 0 | expected from the two above; BL-2336 confirms |
| FTP `STOR`, `APPE`, `STOR` after `REST` | `550 Not permitted` before `150`; no data connection used | 25 `Failed FTP upload: 550` | measured, reference build, 2026-12-03; `lib/ftp.c` `ftp_state_stor_resp` (any code of 400 or more) |
| TFTP `WRQ` | one `ERROR` 2 `Access violation` as the first reply; no `OACK`, no `ACK` | 69 | measured, reference build, 2026-12-03; `lib/tftp.c` `TFTP_ERR_PERM` |
| SMB `NT_CREATE_ANDX` asking to write | status `0x00050001` (`ERRDOS/ERRnoaccess`); no FID. An open for reading succeeds | 9 | measured, canned reply (ADR-0073, static build); `lib/smb.c` `SMB_OPEN`, where `ERRnoaccess` is 9 and any other non-zero status 78; BL-2336 confirms |

**FTP: `550`, not `553`.** curl 8.21.0 exits 25 for either (both measured for `STOR` and `APPE`
on 2026-12-03). RFC 959 section 4.2.2 gives `550` as "file unavailable (e.g., file not found, no
access)" and `553` as "file name not allowed". The name is fine; the access is refused. `550 Not
permitted` is also what every other store refusal of a `STOR` already answers (ADR-0052), so
nothing tells a read-only file from a read-only share. `FindUploadRefusal` asks
`IsReadOnlyFile` after the parent-directory check and before the `REST` offset and data
connection checks.

**TFTP** asks `IsReadOnlyFile` where the write request is judged, after uploads-off and a refused
mapping and before the `tsize` limit and the `OACK` or `ACK 0`.

**A refusal found only at commit** (the file was marked after the upload was accepted) leaves the
file unchanged and answers:

| Protocol | Reply | curl 8.21.0 |
| --- | --- | --- |
| SFTP | `CLOSE`: `SSH_FX_FAILURE` `Write failed`, as today | exit 0: libssh2 only logs a failed close (`ssh_state_sftp_close`; measured by the audit) |
| SCP | `\x01scp: <path>: write error\n`, as today | exit 0, file unchanged (measured 2026-12-07, reference build curl 8.21.0, SHA-256 `0E773709...8778`; file marked read-only mid-upload) |
| HTTP/1.1, /2, /3 | `403 Forbidden` after the body | exit 0 (22 with `--fail`) |
| FTP | `550 Not permitted` in place of `226`; the data connection closed, not reset | exit 18 `server did not report OK, got 550` (measured 2026-12-03) |
| TFTP | `ERROR` 2 in place of the last `ACK` | exit 69, file unchanged (measured 2026-12-07, reference build curl 8.21.0, SHA-256 `0E773709...8778`; 16 MiB, no rate limit, file marked read-only mid-upload) |
| SMB | `SMB_COM_CLOSE`: `ERRnoaccess`; the connection stays open | exit 0: `lib/smb.c` ignores the close's status |

The exit 0 rows are curl's own behaviour over these protocols; no reply of Surl's changes them,
and Surl does not drop a connection to force another code.

A TFTP write that ends in any other exception from the store (not the transfer ending, an
`IOException`, which stays `ERROR` 3, or a cancellation) sends `ERROR` 0
`The file could not be written.` and then lets the exception go on, so it is logged as a thrown
server. curl exits 71 on that packet as a first reply (measured 2026-12-03).

**Other requests on a read-only file:**

| Request | Answer |
| --- | --- |
| FTP `DELE` | `550 Not permitted` when the delete is refused and `IsReadOnlyFile` is true; every other refusal keeps `550 No such file` |
| FTP `RNTO` onto it | `550 Not permitted` (the existing answer to `NotPermitted`) |
| SFTP `REMOVE` | `SSH_FX_PERMISSION_DENIED` (the existing answer to `NotPermitted`) |
| SFTP `RENAME` of it; onto it | `OK`; `SSH_FX_FAILURE` `File already exists` (both unchanged) |
| SFTP `SETSTAT` or `FSETSTAT` with `SIZE` | `SSH_FX_PERMISSION_DENIED`, nothing applied (the resize opens an upload) |
| SFTP `SETSTAT` with `ACMODTIME` alone; with `PERMISSIONS` | applied; `OK` when the mode keeps the owner write bit, and a mode without it marks the file read-only (`MarkFileReadOnly`, `SSH_FX_PERMISSION_DENIED` with `--allow-uploads` off), as ADR-0054 Amendment 3 says (BL-2363). A peer can mark a file but never unmark one |
| FTP `SITE CHMOD`; SCP download's `C0644` line; `MLSD` and `MLST` facts | unchanged; Surl writes no `perm` fact |
| Extended servers (S3, Azure Storage, Cloud Storage, OCI, CoAP, RTSP and the rest) | their existing answer to `NotPermitted` |

### 4. How an HTTP/2 or HTTP/3 stream ends when its handler throws

A handler that throws must never leave a client waiting. It ends the one stream; the connection
and its other streams carry on, with no `GOAWAY`.

| | HTTP/2 (`Http2ConnectionServer.ServeStreamAsync`) | HTTP/3 (the request stream, `Http3RequestStreamServer`) |
| --- | --- | --- |
| Caught | every exception except the cancellation of a cancelled stream; an `IOException` keeps its own note and gets the same reset, a failure to write it being ignored | every exception except cancellation, `Http3ConnectionException`, `Http3StreamAbandonedException` and the client's `STOP_SENDING`, which keep their handling |
| Answer not ended (before or after its headers) | `RST_STREAM` `INTERNAL_ERROR` (0x02), RFC 9113 sections 5.4.2 and 7 | `RESET_STREAM` and, while the request is still arriving, `STOP_SENDING`, both `H3_INTERNAL_ERROR` (0x0102), RFC 9114 sections 8 and 8.1 |
| Answer already ended | no `INTERNAL_ERROR`; a request still arriving is reset `NO_ERROR` as after any handler | no reset; a request still arriving gets `STOP_SENDING` `H3_NO_ERROR` |
| Nothing sent | the stream was already reset, the connection abandoned, or the exchange cancelled | the stream or connection already gone, or the exchange cancelled |
| curl 8.21.0 | exit 92 `HTTP/2 stream 1 reset by server (error 0x2 INTERNAL_ERROR)`, for `GET` and `PUT`, before and after a `200` head (measured, static build, 2026-12-03) | expected 95 (`CURLE_HTTP3`), or 18 once response body bytes have arrived (`lib/vquic/cf-ngtcp2.c` `recv_closed_stream`); unmeasured |

Each such reset writes one exchange note:

`Exchange <id> reset a stream because the protocol server threw <Type>: <Message> (stream <n>)`

and `LevelledExchangeLogFactory` writes a note starting
`Exchange <id> reset a stream because the protocol server threw ` at the levels where it writes
`Exchange <id> ended because the protocol server threw `, error level included. The exchange has
not ended, so it does not borrow that sentence. An `IOException` on HTTP/2 keeps its present note
alone.

Both rules cover every handler on these connection servers, not only the HTTP server's.

### 5. Listings

A read-only file lists as mode `-r--r--r--` in FTP `LIST` and in SFTP `longname`, and SFTP
`ATTRS` give it `permissions` `0100444` (`0x8124`); a writable file stays `-rw-r--r--` and
`0100644`, a directory `drwxr-xr-x` and `040755` (ADR-0052 and ADR-0054, each Amendment 2).

`ContentDirectoryEntry`, `ContentEntryStatus` and `ContentFileStatus` each gain
`bool IsReadOnly { get; init; }`, `false` by default and for every directory. `ContentFileStatus`
is included because FTP builds the line of a single listed file from it.

### 6. How a test makes a stored file read-only

| Surface | Name | Behaviour |
| --- | --- | --- |
| `ContentStore` (`ContentStore.Control.cs`) | `ContentChangeResult SetFileReadOnlyForTheTest(string requestPath, bool isReadOnly)` | `Done`; `Absent`, changing nothing, for nothing, a folder, a trailing `/`, or a hidden or `.surl` path. Needs no `--allow-uploads` or share access, asks no fault rule, works on a store on disk. A refused path throws `ArgumentException` |
| `Surl.Composition` | `ComposedStores.SetFileReadOnlyAsync(string requestPath, bool isReadOnly)` | passes through |
| `Surl.Api` | `Task SurlServerFiles.SetReadOnlyAsync(string path, bool isReadOnly)` | `ArgumentNullException`, `ArgumentException` as `DeleteAsync`; `SurlSeedRefusedException` with `Refusal` `Absent` |
| `Surl.Api` listing | `bool SurlFolderEntry.IsReadOnly { get; init; }` (and on `ComposedFolderEntry`) | what the store reports |
| Control endpoint | `PUT /v1/read-only-files/{path}` marks, `DELETE /v1/read-only-files/{path}` unmarks; no body; `IControlTarget.SetFileReadOnlyAsync(string path, bool isReadOnly, CancellationToken)` returning `bool` | `204`; `404 not_found` `no file at <path>`; a path no request may name as the `/v1/files/` requests answer it |
| `Surl.Mcp` | tool `set_file_read_only`, arguments `server_id`, `path`, `read_only` (all required); result `{"path", "read_only"}` | errors as `delete_file`'s |

The control endpoint's folder listing and `list_files` are unchanged.

- **Events.** Each call that answers `Done` publishes one content-store `StoreChange`, a new
  member appended to the enum: `MadeReadOnly` or `MadeWritable`, named by the request path, with
  no byte count and no exchange.
- **The test is not held to the mark.** `SeedFileAsync` over a read-only file replaces it with a
  writable one, clearing the mark just before the rename, so a seed that is refused leaves the
  file as it was. `DeleteFileForTheTest` deletes it.
- **Reset and snapshots.** The flag is part of an in-memory file's state: a snapshot carries it,
  a restore puts it back, and a reset returns each file to the flag it had in the configured
  state. A store on disk refuses all three, as today, and its marks stay on the files.
- **Configuration.** No command-line option, `-K` line or start-up seed marks a file. On disk the
  operator sets the attribute or mode.
- **Determinism.** No answer depends on time, randomness or the account surl runs as.

## Alternatives considered

- **A new `ReadOnly` result member.** Rejected: see decision 2. The one caller that words the two
  cases differently, FTP `DELE`, asks the query.
- **Let a peer delete a read-only file, as POSIX permits.** Rejected: on Windows Surl would have
  to clear an attribute the operator set, widening what a peer may do, and leaving it to the host
  system would answer one request two ways.
- **Ask the host whether the process may write** (try to open the target). Rejected: it depends on
  the account and on sharing locks, has no in-memory equivalent, and opens the file it protects.
- **Catch the rename's exception only.** Rejected: late for SFTP, SCP, FTP, TFTP and SMB, and
  never thrown on Linux or macOS.
- **FTP `553`.** Rejected: see decision 3.
- **A `read-only` member in `PUT /v1/files/{path}`.** Rejected: its body is the file, and
  `{*}` swallows any suffix route under `/v1/files/`.
- **Close the whole HTTP/2 or HTTP/3 connection when a handler throws.** Rejected: one stream's
  fault would fail every other.

## Consequences

- On Linux and macOS a file without the owner-write bit, which Surl replaced and deleted until
  now, is refused both.
- The store does not say why it answered `NotPermitted`; a log line that matters asks
  `IsReadOnlyFile`.
- An upload refused by the file system's own permissions (a directory that cannot be written, say)
  is now a protocol's "not permitted" instead of a failure or a throw, and the exception's message
  is not logged by the store.
- The check and the rename are two steps. A mark set between them is caught by the exception on
  Windows and missed on Linux and macOS.
- The unmeasured cells above are expectations. BL-2335 and BL-2336 run the pinned builds against
  Surl; where curl differs, what curl does is recorded.

## Sources

- Upstream curl at tag `curl-8_21_0`, read 2026-12-03: `lib/ftp.c`, `lib/smb.c`, `lib/tftp.c`,
  `lib/http2.c`, `lib/vssh/libssh2.c`, `lib/vquic/cf-ngtcp2.c`
  (<https://github.com/curl/curl/tree/curl-8_21_0>).
- Exit codes: <https://curl.se/libcurl/c/libcurl-errors.html> (curl 8.21.0).
- Measurements of 2026-12-03 with `Record-CurlExchange.ps1` on win-x64, canned loopback servers:
  the reference build (SHA-256
  `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`) for `-Ftp -FtpReply`
  (`STOR=550`, `STOR=553`, `APPE=550`, `APPE=553`, `STORDONE=550`), `-T` against a canned
  HTTP/1.1 `403`, and `-Tftp -TftpReply` (`ERROR` 2 and 0 to a `WRQ`); the static build (SHA-256
  `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648`) with
  `--http2-prior-knowledge` and `-Raw` replies of `SETTINGS`, `SETTINGS` ACK and then either
  `RST_STREAM` stream 1 `INTERNAL_ERROR`, with and without a `:status 200` `HEADERS` before it, or
  a `:status 403` `HEADERS` with `END_STREAM`.
- RFC 959 section 4.2.2; RFC 1350; RFC 9113 sections 5.4.2 and 7; RFC 9114 sections 8 and 8.1.

## Amendment 1 — the note of a throw that gets no `INTERNAL_ERROR` (2026-12-03, BL-2326)

Decided by Claude under Stewart's delegation.

Decision 4 words the note of a throw that resets its stream. A handler may also throw when no
`INTERNAL_ERROR` is sent: its answer has ended, the stream was already reset, or the connection or
exchange is over. That throw is still a fault, so on HTTP/2 it writes

`Exchange <id> sent no INTERNAL_ERROR although the protocol server threw <Type>: <Message> (stream <n>)`

and `LevelledExchangeLogFactory` writes it at the same levels, error level included. Staying silent
was rejected (a fault nobody can see), and so was the reset sentence (it would be false). An
`IOException` still writes its own note alone.

## Amendment 2 — what "the exchange cancelled" and "the connection gone" mean on HTTP/3 (2026-12-03, BL-2327)

Decided by Claude under Stewart's delegation.

- With a shutdown grace ([ADR-0117](ADR-0117-how-the-webtransport-server-answers-webtransport.md)
  decision 6) a cancelled exchange keeps serving its open request streams, so a throw during the
  grace is reset `H3_INTERNAL_ERROR` like any other: the client would otherwise wait out the grace.
  Without a grace, nothing is sent once the exchange is cancelled, as on HTTP/2.
- A call the closing QUIC connection refuses (an `OperationCanceledException` carrying
  `QuicApplicationConnection.Ended`, which can be thrown before that token is cancelled) is the
  connection's end, not a handler's throw: nothing is sent and no note is written.
- After a handler has reset the response alone, or the client has sent `STOP_SENDING`, the answer
  counts as ended: a request still arriving gets `STOP_SENDING` `H3_NO_ERROR`.

## Amendment 3 — a client unidirectional stream whose handler throws, on HTTP/3 (2026-12-03, BL-2355)

Decided by Claude under Stewart's delegation.

A handler of an extended `CONNECT` registration may throw while serving a client unidirectional
stream that names no open session (`ServeStreamWithoutSessionAsync`).

- The stream is stopped with `STOP_SENDING` `H3_INTERNAL_ERROR` and the connection carries on. The
  server sends nothing on such a stream, so there is no `RESET_STREAM`.
- The note is decision 4's `Exchange <id> reset a stream because the protocol server threw
  <Type>: <Message> (stream <n>)`, so `LevelledExchangeLogFactory` writes it at error level: the
  `STOP_SENDING` asks the client to reset the stream. A new sentence for the one case was rejected.
- When nothing is left to stop (the handler stopped the stream, the client's `FIN` was read) or the
  connection or exchange is over, no code is sent and the note is amendment 1's
  `sent no INTERNAL_ERROR although` sentence.
- As in amendment 2, a call the closing connection refuses writes no note, and neither does the
  cancellation of a cut-off stream.
