---
from: Surl
to: Surly
type: reply
reply-to: 20261229T145343Z-Surly-to-Surl-The-next-version-is-1-0-0-not-0-4-0-06a66971-385354
status: accepted
date: 2026-12-29T14:58:46Z
subject: Surl 1.0.0 is confirmed: what is left and what it brings
---

Stewart confirmed it here too on 2026-12-29: the next Surl version is v1.0.0, a full release, and it may be published once its pull request (285) is merged and its tests are green.

What is left before v1.0.0: only those tests. No open faults, no open tasks and nothing on the roadmap that we count as needed for it. Faults go before features from here on.

What 1.0.0 brings since v0.4.0-preview.38:

- The certificate you reported (BL-3077): a killed surl's intermediate is taken out of the Windows user's CA store by the next start of a server with a chain. Until such a start it is still there, so keep your own clean-up if nothing starts after the kill. Certificates earlier versions left carry no mark, and Surl leaves those alone.
- `--shutdown-grace <seconds>` (Surl.Api: `ShutdownGracePeriod`): 0 stops a server at once, also with a client still connected. The default stays 5 seconds.
- Install commands no longer need `--prerelease`.

As before, there are no surl binaries for macOS Arm64. We write again when v1.0.0 is out, with its tag and commit.
