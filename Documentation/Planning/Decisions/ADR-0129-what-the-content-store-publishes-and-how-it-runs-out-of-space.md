# ADR-0129 — What the content store publishes, and how it runs out of space

- **Status:** Accepted
- **Date:** 2026-11-05
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-789,
  which built it.
- **Amends:** [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decision 1: `StoreChange` gains
  `Renamed`, `Created` and `MetadataStored`, and `StoreChangedEvent` gains `PreviousName`.
- **Amended by:** [ADR-0168](ADR-0168-how-the-content-store-and-the-mail-store-learn-the-exchange-behind-a-write.md) (the content-change rule: `ExchangeId` is set when the caller was built for an exchange).
- **Amended by:** [ADR-0052](ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md) Amendment 1 (amendment 1, item 2: the FTP note ends "the data connection was closed", not "reset", since BL-2210).
- **Details:** ADR-0124 decision 4's `out-of-space` row for the content store.

## Context

ADR-0124 decision 1 fixed `StoreChangedEvent(Store, Change, Name, ByteCount, ExchangeId)` and an
eleven-member `StoreChange` with `Written` and `Deleted` as the only content changes. BL-789 asks
the content store to publish every change it makes - a file written or replaced, deleted or
renamed, a folder created or removed, object metadata stored - with a rename as one event, not a
delete and a write. Nothing in decision 1 could say "renamed from", "folder created" or "metadata
stored". Nothing here is a byte upstream curl sends or expects: these are test-facing surfaces.

## Decision

1. **The contract grows, never changes.** `StoreChange` gains, after `Restored`: `Renamed` (a
   file, folder or mailbox renamed in one step), `Created` (a folder or mailbox created) and
   `MetadataStored` (an object's upload metadata stored). `StoreChangedEvent` gains the
   `init` property `PreviousName`, set only for `Renamed`, so every existing constructor call
   compiles and means what it did. The mail store may use `Renamed` and `Created` for mailboxes.
2. **Content changes** (`Store` is `Content`; `ExchangeId` is `null`, because the store's API
   carries no exchange - a later task may carry it through `ContentCaller`):

   | What happened | `Change` | `Name` | `ByteCount` |
   | --- | --- | --- | --- |
   | a file written, replaced or appended to (`WriteUploadAsync`, `AppendUploadAsync`, a committed `ContentUploadSession`) | `Written` | the file | the file's whole length after the write |
   | a file deleted (`DeleteFile`) | `Deleted` | the file | `null` |
   | a file or folder renamed (`RenameEntry`, `RenameEntryWithoutReplacing`) | `Renamed`, `PreviousName` the old name | the new name | `null` |
   | a folder created (`CreateDirectory`) | `Created` | the folder | `null` |
   | an empty folder removed (`RemoveEmptyDirectory`) | `Deleted` | the folder | `null` |
   | object metadata stored (`ObjectMetadataIndex.StoreAsync`, outcome `Stored`) | `MetadataStored` | `/` and the key | `null` |

   `Name` is the request path that reaches the entry - `/`-separated, starting with `/`, a
   share's name first (`/team/x.txt`) - never a full path on the host, so a test reads the same
   name on every platform and for memory or disk. A change is published after it is made; a
   refused, absent, too large or failed change publishes nothing. Setting a last write time is
   not published: it changes no content a test reads. Never the bytes.
3. **Out of space.** Before an upload writes (`WriteUploadAsync`, `AppendUploadAsync`) and before
   a `ContentUploadSession` commits, the store asks `IFaultPlan.FindAsync` at a
   `FaultStage.StoreWrite` point with `Path` the published name and `Scheme` and `Account` from
   the mapping's `ContentCaller`. An `OutOfSpace` rule is applied: the upload answers the
   existing `ContentUploadResult.TooLarge` - the outcome a full store already has, which every
   file server already words - without reading a byte (a session's temporary file is deleted,
   the target kept), and the store publishes `FaultAppliedEvent(rule.Id, OutOfSpace, StoreWrite,
   null, name)`. Scoping by path or share is the plan's matching (a rule's `path` of `/team`
   covers the share); `times` is spent by the plan. A rule of another kind found at a store write
   is not applied. No distinct out-of-space result is added, so no file server changes.
4. **Defaults.** `ContentStore`'s five-argument constructor and `ObjectMetadataIndex`'s
   constructor take the publisher (and the store the plan) as optional trailing parameters;
   `null` is `DiscardingSurlEventPublisher` and `EmptyFaultPlan`, so every existing caller and
   test behaves as before. `Surl.Composition` passes the instance's own (BL-803).

## Consequences

- A test can watch an upload over FTP land (`Written`, `/uploads/a.txt`) before reading it over
  HTTP, and make uploads under `/uploads` fail on purpose with `out-of-space;path=/uploads`.
- `ExchangeId` on a content change is `null` until the exchange is carried to the store.

## Amendment 1 (2026-11-21, BL-1524): a refusal by an `out-of-space` rule is noted by its rule

**Decided by Claude under Stewart's delegation.** Decision 3 reused `TooLarge` for an `OutOfSpace`
rule, so a file server's exchange-log note said "the upload grew past the limit of <n> bytes" when
nothing had grown past anything, and named no rule. A log line that states something untrue is a
defect (root `CLAUDE.md`, "Say what it does"). Options weighed: a distinct `ContentUploadResult`
member (every file server's `switch` gains a case - FTP, TFTP, HTTP, SMB, CoAP, S3, Azure, GCS and
the MCP `write_file` tool - and the enum is a public contract); the store writing the note itself
(it has no exchange log); the rule's ID carried beside `TooLarge`. The last changes the fewest
servers, so:

1. **How a server learns the rule.** `ContentCaller` gains the read-only property
   `RefusedByFaultRuleId` (`string?`, `null` until a refusal) and the store sets it, before it
   answers `TooLarge`, on a caller built by `ContentCaller.ForExchange` (ADR-0168) - one instance
   per exchange, so nothing is shared between exchanges or instances and no static state is added.
   A caller not built for an exchange (seeds, shared default callers) is never written to and
   keeps `null`. `ContentUploadResult` gains no member and every existing `switch` compiles and
   means what it did.
2. **The note.** A server that gets `TooLarge` reads `caller.RefusedByFaultRuleId`. When it is set the
   note names the rule and states no limit; when it is `null` the note is today's, because the
   upload really did grow past the limit:
   - FTP: `The upload was refused by the fault rule <id> (out-of-space); the partial upload was deleted and the data connection was closed.`
     (it ended `reset` until ADR-0052 Amendment 1, built by BL-2210)
   - TFTP: `The write was refused by the fault rule <id> (out-of-space); the transfer was ended with an error.`
   - HTTP `PUT`: `the upload was refused by the fault rule <id> (out-of-space)`.
   The other servers (SMB, CoAP, S3, Azure, GCS, MCP `write_file`) take the same wording with their
   own framing in later tasks; none is required for the three above to be true.
3. **The wire does not change.** The status or reply each server sends for `TooLarge` (HTTP `413`,
   FTP `552`, TFTP `ERROR 3`, and the others') is byte for byte what it was; only the exchange-log
   note differs. ADR-0129 decision 3's answer of `TooLarge`, rather than HTTP `507`, stands.
4. **Stand-in.** Tests keep observing the fault through `FaultAppliedEvent`; the note is for a person
   reading the log.

## Amendment 2 (2026-12-10, BL-2544): an SFTP, SCP or SMB upload asks the fault rules before its first write

**Decided by Claude under Stewart's delegation.** Decision 3 asks the plan when a session commits.
Measured with the pinned upstream curl (BL-2534, BL-2544), a refusal at the commit is invisible to
SFTP, SCP and SMB clients: curl exits 0 with nothing stored. A refusal of the WRITE is seen: SFTP
exit 79 `curl: (79) Error in the SSH layer`, SMB (static-curl 8.21.0) exit 25 `curl: (25) Upload
failed (at start/before it took off)`, and SCP, refused before the data, exit 25 `curl: (25) failed
to send file`.

1. **One new question.** `ContentUploadSession.RefuseIfOutOfSpaceAsync` asks the plan, at the same
   `StoreWrite` point and with the same event, and ends the session as `TooLarge` with
   `WasRefusedAsOutOfSpace` true when an `OutOfSpace` rule matches. The plan is asked once per
   session: the commit does not ask again after this has.
2. **Who asks.** SFTP before each WRITE's bytes land (the first asks, the rest read the answer),
   SMB before each write, SCP when it opens the upload, before it acknowledges the file header.
   Every other server still meets the refusal at the commit, and `WriteAtAsync` never asks, so FTP,
   TFTP, HTTP and the extended servers answer as before.
3. **The replies** are BL-2534's: SFTP `SSH_FX_FAILURE` "No space left on device", SCP
   `scp: <path>: No space left on device`, SMB DOS-class `ERRHRD/ERRdiskfull` (`0x00270003`, `SmbStatus.DiskFull`), for the refused write and
   again for the close after it. It is not the NT status `STATUS_DISK_FULL`: upstream curl never sets the
   NT-status flag (`SMB_FLAGS2_32BIT_STATUS`), so the server answers DOS error codes (corrected 2026-12-10 in
   BL-2593; it read `STATUS_DISK_FULL`).

## Amendment 3 (2026-12-10, BL-2543 and BL-2566): what each object, registry, CoAP, MCP and RTSP server answers for a refused commit

**Decided by Claude under Stewart's delegation.** Amendment 2 left every server but SFTP, SCP and SMB meeting an
`out-of-space` refusal at the commit, where each answered what it answers for any refused commit (S3, Azure and GCS
`403`, OCI `403` or nothing, CoAP `4.04`, RTSP `403`, the MCP tool "the file is larger than --max-filesize"). None
of these protocols has a no-space reply, so each takes its specification's reply for a service that cannot take the
request now, as S3 and Azure already do for a full metadata index. The test is `ContentUploadSession.WasRefusedAsOutOfSpace`
(for MCP, whose store call opens no session, `ContentCaller.RefusedByFaultRuleId`, amendment 1); a refusal by
`--max-filesize` or the store's own limit keeps each server's reply.

| Server | Reply for the fault | Specification |
|---|---|---|
| S3 (BL-2543) | `503 ServiceUnavailable` | Amazon S3 error responses list `503 ServiceUnavailable`; no no-space code |
| Azure Blob and Data Lake (BL-2543) | `503 ServerBusy` | Azure Storage common REST API error codes list `ServerBusy` (503); no no-space code |
| Google Cloud Storage, XML API | `503 ServiceUnavailable` | the XML API's HTTP status table lists 503 Service Unavailable |
| Google Cloud Storage, JSON API | `503 backendError` (reason and message of its own: `Service is unable to handle request.`) | the JSON API's error table lists `backendError` 503 |
| OCI registry blob upload | `503 UNAVAILABLE` ("service unavailable") | the distribution error codes of Docker Registry v2 (`UNAVAILABLE`); the OCI distribution specification names none for this |
| CoAP Block1 upload | `5.03 Service Unavailable` | RFC 7252 section 5.9.3.4 |
| MCP `write_file` | the tool result with `isError` and the text `no space left on the store` | the MCP tools specification: a failure of the call itself is a tool execution error, not a protocol error |
| RTSP ANNOUNCE and TEARDOWN of a recording | `503 Service Unavailable` | RFC 2326 section 7.1.1 lists 503 and no no-space status |

RTSP is an original protocol, so pinned upstream curl is its oracle: libcurl 8.21.0, run through
`Record-CurlExchange.ps1 -LibcurlRtsp` with a raw `RTSP/1.0 503 Service Unavailable` answer to an ANNOUNCE, completes the
request with `CURLcode 0` and status 503 (the same status ADR-0074 already uses for a refused connection). RTSP's
RECORD still only opens the recording; its refusal is met at the TEARDOWN that commits it, which now answers 503 (it
answered 403) and notes the refusing rule's kind in the exchange log.

The wire for every size-limit refusal is unchanged. The Curl port was not consulted.

## Amendment 4 (2026-12-10, BL-2587): SFTP asks the fault rules at the OPEN of an upload, so an empty file sees the fault

**Decided by Claude under Stewart's delegation.** Amendment 2 made SFTP ask before each WRITE. Upstream curl
8.21.0 sends no WRITE for an empty file, so the plan was first asked at the CLOSE, whose refusal curl only logs.
An empty upload under an `out-of-space` rule exited 0 with nothing stored, and the test that set the fault never saw it.

**Measured.** Pinned upstream curl 8.21.0, the reference build (`UpstreamCurlBuilds.json`,
`C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256
`0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`), run by `PinnedUpstreamCurlOverSsh` from a
throwaway `Surl.Conformance.UnitTests` test (not kept) against a live `surl` started with
`--allow-uploads --fault "out-of-space;scheme=sftp;path=/new.txt"`, uploading a zero-byte file with `-T`:

| Surl answers | curl exit | stderr | file stored |
|---|---|---|---|
| plan asked at the CLOSE (before this amendment) | 0 | none | no |
| plan asked at the OPEN, `SSH_FX_FAILURE` "No space left on device" | 79 | `curl: (79) Upload failed: Operation failed (4/-31)` | no |

Option 2 (store the empty file) needs no measurement of its own: curl cannot tell a stored empty file from a
refused one except by exit 0, which is what it already exits, so the fault would stay invisible to the test.

**Decision: option 1, refuse the OPEN.**

1. **The request.** After the store opens the upload session and before the handle is issued, `OpenForWritingAsync`
   calls `ContentUploadSession.RefuseIfOutOfSpaceAsync`. When it answers true, the reply is `SSH_FX_FAILURE` (4),
   message "No space left on device", with the reason "refused by an out-of-space fault rule" in the exchange log
   (the existing `NoSpace` pair). No handle is issued and the session is already discarded, so nothing is stored.
   This applies to every upload OPEN, empty or not: the plan is asked once per session, so a non-empty upload is
   refused a request earlier than Amendment 2 had it. Its exit stays 79, but its stderr changes from
   `curl: (79) Error in the SSH layer` to `curl: (79) Upload failed: Operation failed (4/-31)`. A fault that fires
   when the client opens is also what a full disk does when it cannot create the file.
2. **Why option 2 was rejected.** It keeps the fault invisible to curl, against the stand-in rule that a test which
   sets a fault sees it. It would also change `Surl.Content.UnitLibrary`'s commit for every server, not SFTP's alone.
3. **The CLOSE.** A session the OPEN refused has no handle, so the CLOSE reply pinned by
   `SshContentChannelHandlersTests.ForSftp_OutOfSpaceRuleForThisListenerAndNothingWritten_AnswersTheCloseFailureNoSpaceLeftOnDevice`
   can no longer happen: the test is rewritten to pin the OPEN reply, and `CommitFailureAsync`'s no-space branch and
   `WriteUnlessOutOfSpaceAsync`'s question, both unreachable once the OPEN has asked, are removed (100% branch
   coverage). The SETSTAT size path, which opens and commits a session at once, still meets the refusal at the commit
   and is not changed.
4. **Files.** `SftpSession.Writes.cs` in `Surl.Protocol.Ssh.UnitLibrary` and its tests, plus the live test
   `Upload_OutOfSpaceFault_Exits79AndStoresNothing` in `Surl.Conformance.UnitTests` (new stderr line). Nothing lies
   outside the SSH library, so no task is added to BL-2588's `depends-on`; BL-2588 builds this and BL-2589 pins it.
5. **SCP.** An empty SCP upload is not affected: SCP asks when it opens the upload, before it acknowledges the file
   header (Amendment 2 item 2), whatever the size. Measured with the same build and a zero-byte file: exit 25,
   `curl: (25) failed to send file`, nothing stored, the same as for a non-empty file.

The Curl port was not consulted.