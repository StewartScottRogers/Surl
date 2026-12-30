---
id: BL-3108
title: Decide how surl answers SFTP statvfs, chown and chgrp, and FTP SITE CHMOD
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0241-statvfs-ownership-and-site-chmod-without-exposing-the-host.md, Documentation/Planning/Decisions/ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md, Documentation/Planning/Decisions/ADR-0052-how-the-ftp-server-answers-and-the-ftp-data-connection-seam.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3108 — Decide how surl answers SFTP statvfs, chown and chgrp, and FTP SITE CHMOD

## Goal

ADR-0241 says what SFTP `statvfs`, `chown` and `chgrp` and FTP `SITE CHMOD` answer without telling a peer anything about the host.

## Context

Part of BL-3090. All fail with curl exit 21. ADR-0054 decision 10 refuses `statvfs` (host disk sizes) and `UIDGID`;
ADR-0052 decision 8 answers every `SITE` with `504`. No ADR may leave a feature out: use store-level figures and
owners, never the host's. ADR-0054 Amendment 3 already marks a file read-only for an SFTP mode without the owner write
bit (`ContentStore.MarkFileReadOnly`, ADR-0198). `statvfs@openssh.com`'s reply is in OpenSSH's `PROTOCOL` file. Say what
curl 8.21.0 does with the reply, from curl's source or a measurement. Links are BL-3109's.

## Acceptance criteria

- [x] The ADR gives every `statvfs` field a value derived from surl's own configuration or constants, the same on every run and platform.
- [x] It says where owners and groups are kept, what reports them (`STAT`, `longname`, FTP listings), what reset and snapshot do, and the event each change publishes.
- [x] It says what `SITE CHMOD` answers for modes with and without the owner write bit, a bad mode and a missing path, and what other `SITE` words answer.
- [x] It says which of these need `--allow-uploads` or an option of their own, and whether a test can seed an owner.
- [x] ADR-0054 and ADR-0052 each gain an amendment pointing to it; it is marked "Decided by Claude under Stewart's delegation" and indexed.
- [x] Anything it decides that BL-3110 to BL-3118 do not cover is filed as a new task.

## Notes

- ADR-0241 written. curl 8.21.0 and libssh2 1.11.1 cited from source; nothing measured. Follow-ups filed: BL-3128 to BL-3132; BL-3111 and BL-3114 gained the files ADR-0241 needs in their touches.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. ADR-0241 says what statvfs, chown, chgrp and SITE CHMOD answer without telling a peer about the host.
