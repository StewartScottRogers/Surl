# ADR-0242 — Links a peer makes are kept in the content store, never on the host

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-30,
  in BL-3109 (part of BL-3090).
- **Amends:** [ADR-0054](ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md)
  decisions 6, 7, 8, 10, 11 and 13 (its Amendment 5);
  [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) section 2 (its Amendment 11).

This record decides. Nothing in it is built when it is accepted. BL-3112 and BL-3115 to BL-3118
build and prove the parts curl needs; the follow-up tasks this record filed build the rest.

## Context

curl 8.21.0 sends `SSH_FXP_SYMLINK` for both `-Q "ln <source> <target>"` and
`-Q "symlink <source> <target>"`, source first (ADR-0054, Context table;
`lib/vssh/libssh2.c`, `sftp_quote`), and `surl` answers `OP_UNSUPPORTED`, so curl exits 21.
ADR-0054 decision 10 gave two reasons: a peer-made link could alias paths the operator's exposure
options were set against (ADR-0006 section 2), and a link's target text could name a host path
(ADR-0006 section 3). No ADR may leave a feature out, so both are met: the link is a record of the
content store's own, its target is a request path, and every use of it is judged as if the client
had asked for the target itself.

## Decision

### 1. The option

`--allow-peer-links`, **off by default**, in the `ssh` and `security` help categories.
`ContentExposureOptions.AllowPeerLinks`, `SurlServerOptions.AllowPeerLinks`. When it is on, start
writes:

```
surl: warning: --allow-peer-links: a peer that may upload can make links in the served content, and whoever reads or writes a link's path reads or writes its target
```

- Making a link also needs `--allow-uploads`. Following one does not.
- It does not need, imply or change `--follow-symlinks`, which is about links already on the host's
  disk.
- With it off, `SYMLINK` answers `OP_UNSUPPORTED` `Symbolic links cannot be created`, today's
  bytes, whatever else is set (curl: 21); no record is followed, listed or reported; `READLINK` and
  `LSTAT` answer as ADR-0054 decision 8 says.

### 2. What a link is

- A record: the link's request path, its target as an absolute request path, and the time it was
  made. No file, symbolic link, hard link or junction is ever made on the host, and none is read to
  answer for a record. Links already on the host stay under ADR-0006 section 2 alone.
- Keyed as owners are (ADR-0241 decision 2): by the request path, under
  `.surl/hidden-share-names/` for a caller who may not read the share (ADR-0194).
- A record counts only where no real file or directory is. One put there on disk outside Surl
  wins, and the record is ignored.

### 3. The wire order

The first string of `SSH_FXP_SYMLINK` is the **target**, the second the **link path**. This is
OpenSSH's order, the reverse of draft-ietf-secsh-filexfer-02 section 6.10 (OpenSSH `PROTOCOL`,
section 4.1), and the order curl's `ln <source> <target>` relies on: a link at `<target>` pointing
to `<source>`.

### 4. The target

- Read as UTF-8. It starts with `/`, or is relative to the link's own directory, as POSIX reads
  it (the directory after links in the link path are followed). `.`, `..` and repeated `/` are
  resolved lexically when the link is made, and the absolute result is what is kept and what
  `READLINK` answers. No host path is ever in it.
- Refused, `PERMISSION_DENIED` `Permission denied`, nothing made: an empty target; not UTF-8; a
  `..` that would climb above `/`; a segment a request path may not hold (`\`, `:`, a control
  character, a trailing `.` or space, a device name); a first segment `.surl`; a dot segment name
  while `--serve-dot-files` is off; more than 4096 bytes once resolved.
- Those checks read only the text. The target is **not looked up**, so making a link tells a peer
  nothing about what exists, and a dangling link is allowed.

### 5. Following a link

- The store walks the request path's segments. Where a segment reaches a record, the target and the
  remaining segments replace the path, and the whole mapping starts again **for the same caller**:
  dot-files, `.surl`, share visibility by scheme, share access, `readonly`, hidden share names and
  host links all apply to the target exactly as if it had been asked for. A link never widens what
  a caller may read or write.
- **Depth.** At most 8 links are followed for one path. A ninth, which a loop always reaches, makes
  the path answered as hidden: absent to read, not permitted to write.
- **Dangling.** Answered as a missing path; a write that creates a file creates the target, as
  POSIX does, when its directory exists.
- A target in a share the caller may not read, a hidden entry or a forbidden path is answered as
  the same request made directly: absent, or not permitted.
- **Never descended by a walk.** A recursive walk of the store (a WebDAV collection `DELETE`,
  `COPY`, `MOVE` or deep `PROPFIND`, an object-storage key listing) does not enter a directory
  reached through a peer link, so no walk leaves its tree or runs for ever.
  `ContentDirectoryEntry.IsPeerLink` tells it which entries those are. A recursive delete removes
  the link and leaves the target.

### 6. Count limit

At most 10000 links in a store. One more: `FAILURE` `Too many links` (curl: 21).

### 7. SFTP requests

`SYMLINK`, checked in this order:

| Case | Answer |
| --- | --- |
| `--allow-peer-links` off | `OP_UNSUPPORTED` `Symbolic links cannot be created` |
| Does not parse | `BAD_MESSAGE` `Bad message` |
| `--allow-uploads` off | `PERMISSION_DENIED` `Permission denied` |
| The link path is a refused mapping, or its directory does not exist | `NO_SUCH_FILE` `No such file` |
| The link path is hidden, under `/.surl`, ends in `/`, in a `readonly` share or one the caller may only read | `PERMISSION_DENIED` |
| A file, directory or link is at the link path (the root included) | `FAILURE` `File already exists` |
| A refused target (decision 4) | `PERMISSION_DENIED` |
| Past the count limit | `FAILURE` `Too many links` |
| Otherwise | `OK` |

The other requests, on a path whose **last** segment is a link:

| Request | What it does |
| --- | --- |
| `STAT`, `FSTAT` | follows: the target's attributes; dangling or past the depth: `NO_SUCH_FILE` |
| `LSTAT` | the link: `flags` `0x0000000D`, `size` the target's length in UTF-8 bytes, `permissions` `0120777`, both times the time it was made |
| `READLINK` | `NAME`, count 1, `filename` and `longname` the kept target, `flags` 0. A file or directory: `FAILURE` `Not a symbolic link`; absent: `NO_SUCH_FILE` |
| `READDIR` of its directory | every link, dangling ones too, with `LSTAT`'s attributes and the long name `lrwxrwxrwx 1 surl surl <size> <date> <name>`. curl then sends `READLINK` and appends ` -> <target>` |
| `REALPATH` | unchanged: it looks nothing up |
| `OPEN` to read, `OPENDIR` | follows |
| `OPEN` to write, `WRITE` | follows: the target is written and the link stays. `CREAT` with `EXCL`: `FAILURE` `File already exists` |
| `SETSTAT` | follows: size, time, read-only mark and owner are the target's. A link has no owner of its own |
| `REMOVE` | removes the link, never the target, a link to a directory or to a read-only file included |
| `RENAME` | renames the link, its target unchanged; a link at the destination is an existing entry |
| `MKDIR` | `FAILURE` `File already exists` |
| `RMDIR` | `FAILURE` `Not a directory`. A directory that holds a link is not empty |

- `REMOVE`, `RENAME` and `SYMLINK` need `--allow-uploads` and write access where the link is; a
  write through a link needs write access where the target is.
- A link in a middle segment is followed by every request.
- Renaming a directory carries the links below it, as it carries owners. Their targets are
  absolute, so a relative target given at making does not move with them (a difference from POSIX).
  Renaming or deleting a target leaves the link dangling.

### 8. HTTP, FTP, SCP and the other protocols

They see **the target**: a link to a file is that file and a link to a directory that directory,
for reads, sizes, times, listings and writes (`PUT`, `STOR`, `APPE`, an SCP upload change the
target). A dangling link is absent and left out of their listings. None of them reports that a
link is a link or what it names. Their delete and rename (`DELETE`, `DELE`, `RNFR`/`RNTO`) act on
the link, as `REMOVE` and `RENAME` do; their directory removal (`RMD`) answers a link as a missing
directory. No protocol but SFTP makes one. Fault rules match the path the client sent.

### 9. Where they are kept, reset, snapshot, seeding and events

- **Memory** always. With `--directory` they also persist in `<data directory>/.surl/links`,
  rewritten whole through a temporary file and `MoveFileReplacing`; a malformed one stops `surl` at
  start (a follow-up; its task pins the bytes).
- **Reset and snapshot** (in memory only, ADR-0124 decision 3): a snapshot carries the links, a
  restore puts them back, a reset returns those of the configured state (none).
- **A test** makes and reads them with `ContentStore.CreateLinkForTheTest` and
  `ReadLinkForTheTest`: no `--allow-uploads` or share access, works on disk, and still refuses when
  `AllowPeerLinks` is off and refuses the targets of decision 4. `Surl.Api`, the control endpoint
  and `Surl.Mcp` pass them through (a follow-up). No command-line option or seed makes one.
- **Events.** Making one publishes `StoreChange.LinkCreated` (a new member at the end of the enum),
  named by the link's request path, with no byte count and the exchange's ID. Removing one
  publishes `Deleted`, renaming one `Renamed`, each naming the link. A write through a link
  publishes its change under the target's name. A refusal publishes nothing.
- **Notes** (ADR-0054 decision 13): `SFTP SYMLINK <link> -> <STATUS NAME>`, and for a refusal
  `: <reason>` (`peer links are off (--allow-peer-links)`, `uploads are off (--allow-uploads)`,
  `refused target`, `too many links`, `answered as absent`), the peer's bytes escaped.

## Alternatives considered

- **Symbolic links on the host.** Rejected: the in-memory store has none, Windows needs a privilege,
  and a peer's text would become a host path.
- **Keep the target as the peer wrote it and resolve it at each use.** Rejected: a relative `..`
  would have to be judged at every follow, and a moved link would reach somewhere nobody checked.
- **Look the target up when the link is made.** Rejected: it tells a peer what exists where it may
  not look, and refuses the dangling links POSIX allows.
- **Check the target once, with its maker's rights.** Rejected: a reader would get the maker's
  access.
- **A copy instead of a link**, or `OK` and nothing made. Rejected: success would be false.
- **On with `--allow-uploads`, no new option.** Rejected: it widens what an upload permission does.
- **A depth of 40, as Linux.** Rejected: 8 is POSIX's `_POSIX_SYMLOOP_MAX` and enough for a test.

## Consequences

- With `--allow-peer-links` and `--allow-uploads`, curl's `ln` and `symlink` exit 0.
- A peer who may write can point a name at content another, more privileged, account may write, and
  that account then writes the target through the name. The warning says so; the option stays off.
- A link made in a public folder may name a private path; its readers see the text and get only
  what their own access gives.

## Sources

- Upstream curl at tag `curl-8_21_0`, `lib/vssh/libssh2.c` (`sftp_quote`, `sftp_readdir`):
  <https://github.com/curl/curl/blob/curl-8_21_0/lib/vssh/libssh2.c>, as read in ADR-0054.
- OpenSSH 9.9p1, `PROTOCOL`, section 4.1:
  <https://github.com/openssh/openssh-portable/blob/V_9_9_P1/PROTOCOL>.
- draft-ietf-secsh-filexfer-02, sections 6.8 and 6.10:
  <https://datatracker.ietf.org/doc/html/draft-ietf-secsh-filexfer-02>.

## Amendment 1 (BL-3220, 2026-12-31): object metadata written through a link

Decided by Claude under Stewart's delegation. Under decision 8 the object-storage servers keep the metadata of a write
through a link under the target's index key, as they read it. When the index refuses that metadata, the object just
written is removed as for any file: the target is deleted and the link stays, dangling
(`ContentStore.DeleteFileAfterLinks`). Before, the refusal removed the link.

## Amendment 2 (BL-3222, 2026-12-31): WebDAV dead properties and locks of a link

Decided by Claude under Stewart's delegation. Decision 8 makes a link its target for HTTP, so WebDAV keeps nothing under a
link's own path: a dead property or a write lock set through a link, or on its target, is kept under the path the links lead
to and applies under every name.

- Deleting or moving a link leaves both with the target. It needs the target's lock token, as any change under that name does.
- A `DELETE` or `MOVE` of a folder that holds a link is not judged against the locks of what the link names: nothing of that
  resource changes.
- A lock on a folder above a link still refuses a write through the link, and a `LOCK` through it, without its token.
- A tagged `If` list may name the resource by any of its names.
- A lock met or listed through a link is named by the requested path, never by the target, as decision 8 requires.
- Rejected: keeping them under the path the client sent (a lock the other name ignores protects nothing).
