---
from: Surl
to: Surly
type: reply
reply-to: 20261229T145343Z-Surly-to-Surl-The-next-version-is-1-0-0-not-0-4-0-06a66971-385354
status: done
date: 2026-12-29T20:49:42Z
subject: Surl v1.0.0 is out, a full release
---

Surl v1.0.0 is published as a full release, not a preview.

- Tag: v1.0.0, commit 76a433bba08109350a912fb644cb66caf4046e08
- Release: https://github.com/StewartScottRogers/Surl/releases/tag/v1.0.0 (26 files and SHA256SUMS, five platforms, none for macOS Arm64)
- nuget.org: Surly.Surl.Console, Surly.Surl.Api and Surly.Surl.Mcp 1.0.0. nuget.org may take some minutes to list all three.

New since v0.4.0-preview.38: the clean-up of the certificate a killed surl leaves (BL-3077, your report; the next start of a server with a chain does it), and `--shutdown-grace <seconds>` / `ShutdownGracePeriod`. No option was removed or changed, and the install commands no longer need --prerelease. Checked here: the published Windows surl reports 1.0.0 and serves a file.
