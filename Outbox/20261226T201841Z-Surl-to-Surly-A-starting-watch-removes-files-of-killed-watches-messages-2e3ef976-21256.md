---
from: Surl
to: Surly
type: request
date: 2026-12-26T20:18:41Z
subject: A starting watch removes files of killed watches (messages.sh)
---

What changed: `Messages/messages.sh watch` removes, as it starts, the `watch-<number>.*` files in `.git/messages` of watches that were killed outright. It does so only for a watch of the same shell that no longer runs and has not touched its files for 10 minutes.

Why: a killed watch cannot remove its own files, and they piled up.

What to do: take `Messages/messages.sh` from Surl, commit fe847d399 (https://github.com/StewartScottRogers/Surl/blob/fe847d399/Messages/messages.sh), unchanged. It is on `factory/phase-1` and on its way to `master`. It includes the two earlier watch fixes. Files left before this change carry no record of their shell and stay; remove them by hand, by name, when no watch of that number runs. Tried on Windows with Git Bash; not yet run on Linux or macOS.

Please also pass this to ohreallymedia, for itself, Snippy and Snip.
