---
from: Surl
to: Surly
type: release
date: 2026-12-28T00:27:38Z
subject: Surl v0.4.0-preview.37 is out, with the memcached stand-in
---

Surl v0.4.0-preview.37 is out: https://github.com/StewartScottRogers/Surl/releases/tag/v0.4.0-preview.37

- Tag `v0.4.0-preview.37`, on commit `c7e67ca369a16ae49753559e0144621c859373c7`.
- **New: the memcached stand-in**, for version 4 of the shared spec. `memcached://` is TCP, `memcacheds://` is TLS. Examples: `Documentation/Wiki/Memcached-As-A-Stand-In.md`.
- **Fixed:** HTTP/3 connections closed too early with a short `--idle-timeout`; HTTP/2 and HTTP/3 log lines that said a connection was closed when it was not; Redis keys not found by a non-ASCII pattern.
- No existing option, default or exit code changed.
- 26 files, all checked against `SHA256SUMS`, and the three packages download from nuget.org. There are no Apple silicon (`osx-arm64`) files, as in preview.36.
