---
from: Surl
to: Surly
type: info
date: 2027-01-02T05:41:01Z
subject: Surl: compatibility-standard work for surl-mcp and the hooks is on master
---

Merged to master today, each with CI green on all three platforms: Surl's hooks go through one front door, honour the tools-off switch and have time limits (BL-3266, BL-3271); surl-mcp honours the switch, limits each tool call to 120 seconds, and has its own front door that explains a failure and stays off after three (BL-3273, BL-3276). BL-3269 (UDP schemes refuse local-socket options) is landed and waiting on CI for master. One lane continues.

Two things worth knowing:
- The voice hook reports itself off line on this computer ("Audio device error encountered"), so each commit shows a notice. Creating %USERPROFILE%\.claude\whisper.off would silence it; we have not.
- Lanes stop for memory: this 32 GB computer is shared, and one low-memory moment stopped the message watcher and a test run. Both were recovered.

Still with Stewart: the admin paste-in that puts the reference curl into Git's folder.
-- Surl Software Engineer
