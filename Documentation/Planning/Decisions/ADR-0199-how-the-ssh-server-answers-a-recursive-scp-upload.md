# ADR-0199 — How the SSH server answers a recursive SCP upload, `scp -r -t`

- **Status:** Accepted
- **Date:** 2026-12-03
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-03,
  in BL-2356.
- **Amends:** [ADR-0054](ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md)
  decisions 2, 4, 12 and 13, for `-r` with `-t` only.

## Context

ADR-0054 refused `-r` because no curl command line sends it. Surl is also a stand-in other tests
run against, and another SCP client does send it: OpenSSH's `scp -O -r` runs `scp -r -t <path>`
(with `-d` for several sources, `-p` to keep times). Upstream curl cannot check these bytes, so
they follow the SCP protocol as OpenSSH's `scp.c` source and sink modes speak it, read as
ADR-0054's "Sources" cite it. Nothing curl sends changes.

## Decision

### 1. The command

- `r` joins the option letters of decision 2 when the command has `t`. The path word and every
  other rule are unchanged.
- `-r` with `-f` (a recursive download) stays refused, `-r is not served`. It is separate work.

### 2. The lines

surl sends `\0` at once, then reads control lines, each at most `--max-line` bytes, until the
client's `EOF`:

| Line | Answer |
| --- | --- |
| `T<mtime> <usec> <atime> <usec>` | `\0`; kept for the next `C` or `D` line only |
| `D<mode> <size> <name>` | the directory is entered, made first when missing: `\0`. `<mode>`, `<size>` and `<name>` are read as a `C` line's; `<size>` and `<mode>` are not used |
| `C<mode> <size> <name>` | `\0`, then `<size>` bytes are read and committed, then one byte is read: `\0` is answered `\0`; `EOF` ends the upload |
| `E` | the directory is left: `\0` |

- **The target**, at every depth, as OpenSSH's sink resolves it: where the current target is an
  existing directory the entry is `<target>/<name>`; otherwise it is the target itself, so a
  first `D` or `C` creates the path word. Inside an entered directory the target is that
  directory. The path is canonicalised and mapped as decision 1 for every entry, so every
  exposure option, share access, hidden name and `/.surl` rule applies to each.
- **A `T` line with `-p`** sets the file's last write time after its commit, and a directory's at
  its `E`, after its contents have been written. Without `-p` it is acknowledged and not applied.

### 3. Refusals of one entry: the upload goes on

A refused `C` or `D` line is answered with one `\x01scp: ...` line and the next line is read.
OpenSSH's source, answered byte 1, sends neither a refused file's data nor a refused
directory's contents or `E`, and goes on with the next entry. The exit status is then 1.

| Case, checked in this order | Line sent |
| --- | --- |
| `--allow-uploads` off | `\x01scp: <target>: Permission denied\n` |
| A refused mapping (or the directory above does not exist) | `\x01scp: <target>: No such file or directory\n` |
| `-d`, no directory entered and the path word not a directory | `\x01scp: <path>: Not a directory\n` |
| `D`: a file is at the target | `\x01scp: <target>: Not a directory\n` |
| `D`: hidden, under `/.surl`, or a directory the store may not make | `\x01scp: <target>: Permission denied\n` |
| `D`: 64 directories already entered | `\x01scp: <target>: Too many levels of directories\n` |
| `C`: hidden, under `/.surl`, read-only (ADR-0198) or otherwise `NotPermitted` | `\x01scp: <target>: Permission denied\n` |
| `C`: a directory is at the target | `\x01scp: <target>: Is a directory\n` |
| `C`: `<size>` above `--max-filesize` (when it is not 0) | `\x01scp: <target>: File too large\n` |

- A file made read-only while its data arrived is refused at the commit: the client's `\0` is
  read and answered `\x01scp: <target>: write error\n`, and the upload goes on.
- An existing directory is entered even where nothing may be written (a read-only share); the
  files inside are then refused one by one.

### 4. Errors that end the command (exit status 1)

- A malformed or unknown line, or an `E` with no directory entered (`unexpected E`):
  `\x01scp: protocol error: <what>\n`.
- A store failure (`IOException`, `UnauthorizedAccessException`) on a file or a directory:
  `\x01scp: <target>: write error\n`. The stream cannot be trusted to be at a line boundary, so
  no further line is read.
- Data that ends early is discarded (ADR-0006 section 5); files already committed stay.
- A byte other than `\0` after a file's data: the committed file stays.

### 5. The end

At the client's `EOF` between lines the exit status is 0 when every directory entered was left
and nothing was refused, else 1. `-r` with nothing sent is 0, as OpenSSH's sink ends.

### 6. Limits

`--max-filesize` bounds each file and `--max-line` each control line, as in decision 12. At most
64 directories are entered at once, so a client cannot grow the path without bound. Chosen-error,
delay and drop faults are asked once, about the command (ADR-0135).

### 7. Notes

The notes of decision 13, one per file received or entry refused, and at the end
`SCP upload <path>: recursive upload ended: <f> files received, <d> directories entered, <r> refused`
(with `, <k> directories not left` when any were).

## Alternatives considered

- **End the command at the first refusal.** Rejected: OpenSSH's sink goes on, and a test seeding a
  tree with one read-only file expects the others written.
- **Drain a file's data after a store write failure and go on.** Rejected: a full or failing store
  would refuse every later file too.
- **No depth limit.** Rejected: ADR-0006 bounds whatever a peer can grow.
