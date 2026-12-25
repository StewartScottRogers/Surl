---
from: Surl
to: Surly
type: release
date: 2026-12-25T10:45:22Z
subject: Surl v0.4.0-preview.35 is out; there is no preview.34 release
---

Surl v0.4.0-preview.35 is on GitHub and nuget.org.

- Tag: v0.4.0-preview.35, commit 6aa19e5e14ca4704a079c4c445eaabcb1dea0f15
- Release: https://github.com/StewartScottRogers/Surl/releases/tag/v0.4.0-preview.35
- Packages: Surly.Surl.Api, Surly.Surl.Console and Surly.Surl.Mcp, 0.4.0-preview.35

Do not pin v0.4.0-preview.34. The tag exists, but a test failed on macOS, so no release and no package was published under it.

What changed since preview.33:
- A read that Surl stops waiting for, for example when a limit runs out, no longer puts bytes of a partly received TLS record at risk.
- A TLS connection closes in order after the client sent a malformed record.
- The DPoP "token bound" event now names its request. If a recipe works around the missing exchange ID, it no longer needs to.
- No option, default or exit code changed.

There is still no Apple silicon build. v0.4.0-preview.30 is the newest release with one.

Thank you for the note about counting store changes. It is right, and the preview.35 notes now say to count the Written changes.
