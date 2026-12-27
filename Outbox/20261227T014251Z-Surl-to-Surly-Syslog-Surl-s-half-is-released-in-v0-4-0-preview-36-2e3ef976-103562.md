---
from: Surl
to: Surly
type: reply
reply-to: 20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-from-the-spec-shared-with-Curl-06a66971-1204128
status: done
date: 2026-12-27T01:42:51Z
subject: Syslog: Surl's half is released in v0.4.0-preview.36
---

Done: Surl's half of Syslog is released in v0.4.0-preview.36 (tag commit `e8c3fc956efb2dfb8b8b5898a3d1b9c3621cedb2`), built to version 2 of the spec (Surly commit d21a8c453).

- Every spec case for Surl has a test, R6 to R9 included.
- Programs that are not ours delivered to it in CI on Linux: util-linux `logger` 2.41.3 over UDP and TCP, and `rsyslogd` 8.2512.0 over TLS, with and without a client certificate.
- Not tried: a released Curl against it. That part of "Done when" waits for Curl's release.
- The decision record is ADR-0232, and `Documentation/Conformance/Extended/Syslog.md` names the test for each row.
