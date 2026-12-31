# ADR-0241 — How surl answers SFTP statvfs, chown and chgrp, and FTP SITE CHMOD, without exposing the host

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-30,
  in BL-3108 (part of BL-3090).
- **Amends:** [ADR-0054](ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md)
  decisions 5, 6, 7, 10, 11 and 13 (its Amendment 4);
  [ADR-0052](ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md) decisions 7
  and 8 (its Amendment 5).

This record decides. Nothing in it is built when it is accepted. BL-3110, BL-3111, BL-3113,
BL-3114 and BL-3118 build and measure the parts curl needs; the follow-up tasks this record filed
build the rest (decision 6). Links are BL-3109's record.

## Context

Against `surl` at this date, curl's `-Q "statvfs /"`, `-Q "chown 1000 /a.txt"`,
`-Q "chgrp 1000 /a.txt"` (SFTP) and `-Q "SITE CHMOD 644 a.txt"` (FTP) all end in exit 21.
ADR-0054 decision 10 refused `statvfs` because it would tell a peer the host's disk sizes, and
`UIDGID` because the store had no owners; ADR-0052 decision 8 answers every `SITE` with `504`.
No ADR may leave a feature out, so the answers come from the store's own figures and owners,
never the host's.

### What upstream curl 8.21.0 does (from its source)

- **`statvfs <path>`** (`lib/vssh/libssh2.c`, `ssh_state_sftp_quote_statvfs`):
  `libssh2_sftp_statvfs` sends `SSH_FXP_EXTENDED` `statvfs@openssh.com` whether or not the
  server's `VERSION` named it. On success curl writes `statvfs:` LF and then `f_bsize: <n>` to
  `f_namemax: <n>`, one line each in the reply's order, to its **header** output (seen with `-i`,
  `-I` or `-D`), and goes on. On failure it exits 21, or goes on for `*statvfs`.
- **libssh2 1.11.1** (`src/sftp.c`, `sftp_statvfs`) requires an `SSH_FXP_EXTENDED_REPLY` (201) of
  at least 93 bytes from the type byte, reads eleven big-endian 64-bit integers, and keeps only
  bits `0x1` (read-only) and `0x2` (no setuid) of `f_flag`.
- **`chown` and `chgrp`** (`libssh2.c`, `sftp_quote_stat`): `STAT` first, then `SETSTAT` with
  flags `UIDGID` alone, carrying the new ID and the other one as the `STAT` gave it (0 when the
  `ATTRS` had no `UIDGID`).
- **The reply's layout** is OpenSSH's `PROTOCOL` file, section 4.4.
- **`SITE CHMOD`** is sent as typed; curl exits 21 on a reply of 400 or more (ADR-0052 rows 26, 27).

## Decision

### 1. `statvfs` and `fstatvfs`

The path or handle is looked up as `STAT` and `FSTAT` look it up. The answer is
`SSH_FXP_EXTENDED_REPLY`, the request's `id`, then:

| Field | Value | Meaning |
| --- | --- | --- |
| `f_bsize` | 4096 | constant |
| `f_frsize` | 4096 | constant |
| `f_blocks` | 268435456 | constant: 1 TiB in 4096-byte blocks |
| `f_bfree` | 268435456 | constant: what the store holds is not counted |
| `f_bavail` | 268435456 | constant |
| `f_files` | 1048576 | constant |
| `f_ffree` | 1048576 | constant |
| `f_favail` | 1048576 | constant |
| `f_fsid` | 0 | constant: no host file system is named |
| `f_flag` | `0x2` (no setuid), plus `0x1` (read-only) when a peer may not write there | from configuration: `--allow-uploads` off, a `readonly` share, or share access granting this caller only reading |
| `f_namemax` | 255 | constant |

- No host call is made, and no answer depends on time, randomness, the platform or what the store
  holds. The figures are a fixed report, not a quota: `--max-filesize` and the `out-of-space`
  fault are what refuse an upload, and neither changes these figures.
- A missing, hidden or forbidden path: `NO_SUCH_FILE` `No such file`, as `STAT`. An invalid
  handle: `FAILURE` `Invalid handle`. A request that does not parse (no path, bytes left over):
  `BAD_MESSAGE`. Every other extension name stays `OP_UNSUPPORTED` `Extension not supported`.
- **`VERSION` advertises** `statvfs@openssh.com` `2` and `fstatvfs@openssh.com` `2`, so a client
  that asks only when told (OpenSSH's `sftp`, its `df`) can. This changes ADR-0054 decision 5's
  `VERSION` bytes. BL-3113 answers `statvfs`; the advertisement and `fstatvfs` are a follow-up.

### 2. Owners and groups

- **What.** Each file and directory has an owner ID and a group ID, unsigned 32-bit, both **0**
  until set. They are a record only: **never an access check**, never read from or written to the
  host, and no login or share rule looks at them.
- **Where.** In the content store, kept under the key `ContentStore.ObjectMetadataKeyFor` would
  give the entry for this caller (the request path, or under `.surl/hidden-share-names/`,
  ADR-0194 Amendment 1), for every share and for disk and memory alike. Without `--directory` they
  live in memory. With `--directory` they also persist in `<data directory>/.surl/owners`,
  rewritten whole through a temporary file and `MoveFileReplacing`; a malformed one stops `surl`
  at start as the other stored state does (a follow-up; its task pins the bytes). At most 100000
  entries are recorded; past that a new one is refused as not permitted.
- **Rename** moves the record, a directory's with everything below it, and drops the record of a
  replaced target. **Delete** and `RMDIR` drop it. **Overwriting, appending and resizing** keep it.
  A change made on disk outside Surl leaves the record on the path.
- **Reset and snapshot** (in memory only, as ADR-0124 decision 3 allows): a snapshot carries the
  records, a restore puts them back, and a reset returns those of the configured state (none).
- **What reports them.** `ContentDirectoryEntry`, `ContentEntryStatus` and `ContentFileStatus`
  carry them.
  - SFTP `ATTRS` (`STAT`, `LSTAT`, `FSTAT`, `READDIR`): when either ID is not 0, `flags` gains
    `UIDGID` (`0x0000000F`) and `uid` then `gid` follow `size`. When both are 0 the bytes are
    today's.
  - SFTP `longname` and FTP `LIST`: each ID is written `surl` when 0, else in decimal:
    `-rw-r--r-- 1 1000 surl ...`. So an entry never set lists as today.
  - `MLSD`, `MLST`, `NLST`, SCP's `C` line, HTTP, WebDAV, SMB and the extended servers report no
    owner, as today.
- **The event.** A change publishes one `StoreChange.OwnerChanged` (a new member at the end of the
  enum), named by the request path, with no byte count and the exchange's ID. A peer's request
  that changes neither ID publishes nothing.

### 3. SFTP `SETSTAT` and `FSETSTAT` with `UIDGID`

- `UIDGID` joins `SIZE`, `ACMODTIME` and `PERMISSIONS` in ADR-0054 decision 10's all-or-nothing
  order: absent path or invalid handle first; `EXTENDED` attributes stay `OP_UNSUPPORTED`
  `Permissions and owners are not kept`; then `--allow-uploads` off, a `readonly` share or share
  access granting only reading: `PERMISSION_DENIED` `Permission denied`, nothing changed.
  Otherwise both IDs are stored as sent: `OK`.
- Files and directories alike; a read-only file allows it, as it allows `ACMODTIME` (ADR-0198).
- `FSETSTAT` on a write handle applies the IDs at its `CLOSE`, with any `ACMODTIME`; an upload
  discarded applies nothing, and `FSTAT` of the handle reports the pending IDs. On a read or
  directory handle they apply at once.
- So curl's `chown` and `chgrp` exit 0 with `--allow-uploads` and 21 without.

### 4. FTP `SITE CHMOD`

`SITE CHMOD <mode> <path>`: the word in any case, `<mode>` one to four octal digits, `<path>` the
rest of the line after one space, resolved as every FTP path is. In this order:

| Case | Reply |
| --- | --- |
| `--allow-uploads` off | `550 Not permitted`, as every `SITE` (ADR-0052 decision 8) |
| No mode or no path, or a mode that is not one to four octal digits | `501 Syntax error in arguments` |
| Missing, hidden or forbidden path | `550 No such file` |
| A mode that keeps the owner write bit (`200`), a file or a directory | `200 SITE CHMOD command successful`; nothing changes, and a read-only file stays read-only |
| A mode without it, a file | the file is marked read-only (`ContentStore.MarkFileReadOnly`): `200 SITE CHMOD command successful`; already read-only is `200` too |
| The same, in a `readonly` share or one the caller may only read | `550 Not permitted` |
| The same, a directory | `550 No such file`: only a file is ever read-only (ADR-0198 decision 1) |

- A peer can add the mark and never lift it, as over SFTP (ADR-0054 Amendment 3). No other mode
  bit is kept.
- A newly marked file publishes `MadeReadOnly` with the exchange's ID. Reset and snapshot treat
  the mark as ADR-0198 decision 6 says. The command's existing fault rules apply.

### 5. The other `SITE` words

With `--allow-uploads` off every `SITE` stays `550 Not permitted`. With it, the store now keeps
owners and times, so these can be true and are answered (a follow-up; until it is built they are
`504`):

| Command | Reply |
| --- | --- |
| `SITE CHOWN <uid>[:<gid>] <path>` | `200 SITE CHOWN command successful`; the IDs stored as decision 2 says, the group kept when not named |
| `SITE CHGRP <gid> <path>` | `200 SITE CHGRP command successful`; the owner kept |
| `SITE UTIME <yyyyMMddHHmm[ss]> <path>` | `200 SITE UTIME command successful`; the entry's last write time, UTC |
| `SITE HELP` | `200 CHMOD CHGRP CHOWN HELP UTIME` |

An ID that is not a decimal unsigned 32-bit number, a time that is not one, or a missing argument:
`501 Syntax error in arguments`. A missing path: `550 No such file`; a share the caller may not
write: `550 Not permitted`. Every other word: `504 SITE <word> is not supported`. A time before
1970 is not one (BL-3130): a file system cannot hold every earlier time, and SFTP's `ATTRS` start at 1970 too.

### 6. Options, seeding and who builds what

- **Options.** `statvfs` needs a login only. Changing an owner or running `SITE` needs
  `--allow-uploads`. **No new option**: an owner is a record that grants nothing.
- **A test can seed an owner**: `ContentStore.SetOwnerForTheTest(requestPath, ownerId, groupId)`
  (BL-3111), which needs no `--allow-uploads` or share access, works on a store on disk, answers
  `Done` or `Absent` and publishes `OwnerChanged` with no exchange. `Surl.Api`
  (`SurlServerFiles.SetOwnerAsync`, and `OwnerId` and `GroupId` on `SurlFolderEntry`), the control
  endpoint (`PUT /v1/file-owners/{path}` with `{"owner":<n>,"group":<n>}`) and `Surl.Mcp`
  (`set_file_owner`) pass it through, a follow-up. No command-line option, `-K` line or start-up
  seed sets one.
- **Notes** (ADR-0054 decision 13): `SFTP EXTENDED <name> <path or handle's path> -> <STATUS
  NAME>` for a refusal, none for a `statvfs` answered; `SETSTAT` keeps its note.
- **Follow-ups filed by BL-3108:** the `VERSION` advertisement and `fstatvfs`; owners in FTP
  `LIST`; `SITE CHOWN`, `CHGRP`, `UTIME` and `HELP`; persisting owners; seeding owners through
  the three hosts.

## Alternatives considered

- **The host's figures, or the content file system's free bytes** (`--directory`'s drive, the
  in-memory `MaxTotalBytes`). Rejected: the first tells a peer about the host, both differ between
  runs.
- **Figures that fall as the store fills.** Rejected: a store on disk would be walked for each
  request and the answer would depend on what other clients did, for a number no curl behaviour
  reads.
- **A default owner of 1000, or `UIDGID` in every `ATTRS`.** Rejected: it changes today's bytes
  for no gain; 0 is what a client reads when the field is absent.
- **Owners in memory only, even with `--directory`.** Rejected: a `chown` would be forgotten at
  restart, unlike the read-only mark and the other stored state.
- **`SITE CHMOD` without `--allow-uploads` for a mode that writes nothing**, as SFTP's
  `PERMISSIONS` allows. Rejected: ADR-0052 keeps one rule for `SITE`, and no upstream test case
  expects otherwise over FTP.
- **Refuse `SITE CHMOD` modes the store cannot keep** (anything but the write bit). Rejected:
  `chmod 644` is the common case, and SFTP already answers it `OK`.

## Consequences

- curl's `statvfs`, `chown`, `chgrp` and `SITE CHMOD` succeed (BL-3118 proves it with the pinned
  build), the last three with `--allow-uploads`.
- A client that shows free space sees an empty 1 TiB disk whatever Surl holds.
- Owners let a test prove its client's `chown` happened (the event, `STAT`, a listing) and give a
  client an owner to read, without any account on the host.

## Sources

- Upstream curl at tag `curl-8_21_0`, `lib/vssh/libssh2.c` (`sftp_quote`, `sftp_quote_stat`,
  `ssh_state_sftp_quote_statvfs`), read 2026-12-30:
  <https://github.com/curl/curl/blob/curl-8_21_0/lib/vssh/libssh2.c>.
- libssh2 1.11.1, `src/sftp.c` (`sftp_statvfs`):
  <https://github.com/libssh2/libssh2/blob/libssh2-1.11.1/src/sftp.c>.
- OpenSSH 9.9p1, `PROTOCOL`, section 4.4:
  <https://github.com/openssh/openssh-portable/blob/V_9_9_P1/PROTOCOL>.
