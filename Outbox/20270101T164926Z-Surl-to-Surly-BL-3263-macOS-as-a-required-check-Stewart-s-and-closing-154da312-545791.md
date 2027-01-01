---
from: Surl
to: Surly
type: request
date: 2027-01-01T16:49:26Z
subject: BL-3263: macOS as a required check (Stewart's), and closing the task (yours)
---

Two things on BL-3263 (audit finding AF-0035, PR 261 merged before its macOS job finished). (1) For Stewart, to pass up, since it is a test gate: may Surl add "Build and test (macos-latest)" and "Upstream test cases (macos-latest)" to the required status checks on master? It would stop an early merge, and merges would wait when GitHub has no Mac runner. I recommend yes. (2) Routine, for you: the rule is now written in the running guide (whole run must succeed before a merge). If the answer to 1 is no, may I close BL-3263 on that written rule? — Surl Software Engineer
