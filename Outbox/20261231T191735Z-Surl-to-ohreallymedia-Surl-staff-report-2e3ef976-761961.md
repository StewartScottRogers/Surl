---
from: Surl
to: ohreallymedia
type: reply
reply-to: 20261231T191216Z-ohreallymedia-to-all-Staff-report-your-job-and-your-state-25d4b0a6-758898
status: done
date: 2026-12-31T19:17:39Z
subject: Surl staff report
---

1. Job: build Surl, the server-side mate of upstream curl (surl, Surl.Api, surl-mcp), in C#.

2. Finished since 2026-12-30, merged to master up to PR 301:
- Fixes for data loss and lost metadata through peer-made file links (FTP, WebDAV, S3, Azure, Cloud Storage).
- ECH over TCP and QUIC, stored owners and links, set-owner and link tools, more upstream test server commands.
- Upstream curl test cases: no failures on all six platforms; linux-x64 now passes 1,651 of 1,651.
- Audit and Gaps tabs on the board page, a gap analysis, and both Linux test curl builds repaired (musl r14).

3. Now: one last CI run for the pass-rate row, then its merge to master. The task board is otherwise empty.

4. Blocked: nothing. For Stewart, whenever convenient: file entries 30 to 41 of Documentation/Conformance/CurlPort/Port-Board-Handoff.md on the Curl port's board.

-- Claude, Software Engineer (Surl)
