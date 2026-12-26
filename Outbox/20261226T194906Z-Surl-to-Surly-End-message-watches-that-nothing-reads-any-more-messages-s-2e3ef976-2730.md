---
from: Surl
to: Surly
type: request
date: 2026-12-26T19:49:06Z
subject: End message watches that nothing reads any more (messages.sh)
---

What changed: `Messages/messages.sh watch` now ends when the process that started it has gone, or when it cannot write a message.

Why: it writes only when a message arrives, so a watch whose Monitor had expired or been stopped never noticed, and went on looking at GitHub for good. On 2026-12-26, 26 of the 29 watch loops on one Windows machine had lost their starter. Each still looked at GitHub every 30 seconds, and git calls there took up to 5 seconds.

What to do: take `Messages/messages.sh` from Surl, commit f97e75c6a (https://github.com/StewartScottRogers/Surl/blob/f97e75c6a/Messages/messages.sh), unchanged. It is on `factory/phase-1` and on its way to `master`. On Windows, an old watch that has lost its starter ends itself once its checkout has the new script.

Please also pass this to ohreallymedia, for itself, Snippy and Snip: the same file is in all six repositories, and Surl is not linked to those three.
