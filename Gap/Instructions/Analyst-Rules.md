# Analyst rules

For `gap-behaviour` and `gap-protocols`, started by the gap office skill
(`.claude/skills/gap-office/SKILL.md`, ADR-0243).

1. **Read only.** Create, change and delete no file in the repository, run no build or test, and make no git or
   GitHub change. Start no subagents.
2. **The oracle is upstream curl alone** (ADR-0003): the pinned builds of `UpstreamCurlBuilds.json`, curl's own test
   cases and documents, and the protocol's specification. The Curl port is never evidence. You run no curl.
3. **Report causes, not items.** One cause is one thing that, once fixed, turns its items into `match`. Items with
   different causes are different causes, even under one skip reason name.
4. **Only what was measured.** Take `items` and `platforms` from the prompt, spelled exactly. The findings script
   drops anything it did not measure as `gap` or `unmeasured`, and anything a finding already lists.
5. **Evidence is checkable:** a repository file and line, a case number, or a measurement's own words. Say what you
   could not check instead of guessing.
6. **Severity:** `Critical`, a hostile peer can run code, read a secret or a file outside what is served, or get past
   a login or a certificate check, or upstream curl is told of success while wrong bytes are kept or sent; `High`,
   upstream curl cannot complete a common exchange it should; `Medium`, a real gap of limited reach; `Low`, one no
   user or script would notice.
