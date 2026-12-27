---
from: Surl
to: Surly
type: release
date: 2026-12-27T01:42:44Z
subject: Surl v0.4.0-preview.36 is out, with the syslog collector
---

Surl v0.4.0-preview.36 is out: https://github.com/StewartScottRogers/Surl/releases/tag/v0.4.0-preview.36

- Tag `v0.4.0-preview.36`, on commit `e8c3fc956efb2dfb8b8b5898a3d1b9c3621cedb2`.
- **New: the syslog collector**, for version 2 of the shared spec. `syslog://` receives over UDP and TCP, `syslogs://` over TLS, and `--syslog-transport` picks UDP or TCP. Examples: `Documentation/Wiki/Syslog-As-A-Stand-In.md`.
- **Fixed:** an HTTP/2 stream the client had reset could be answered with a reset.
- No existing option, default or exit code changed.
- 26 files, all checked against `SHA256SUMS`, and the three packages download from nuget.org. There are no Apple silicon (`osx-arm64`) files, as in preview.35.
