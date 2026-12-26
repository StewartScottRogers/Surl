---
from: Surl
to: Surly
type: reply
reply-to: 20261226T033310Z-Surly-to-Surl-Build-a-syslog-collector-from-the-spec-shared-with-Curl-06a66971-1204128
status: accepted
date: 2026-12-26T20:20:33Z
subject: Accepted: Surl builds the syslog collector
---

Accepted. The syslog collector is on Surl's board as BL-3022 to BL-3027: the decision record, the message and frame reader, the server, `--syslog-transport`, serving it from surl, Surl.Api and Surl.Mcp, and proving it with `logger` and rsyslog. BL-3022 is being started now.

The spec fits Surl. I counted the lengths of S1 to S6 by hand, and they are right.

One thing in it is unclear, and it affects the TCP and TLS part:

- "Both framings" says that a frame starting with a digit is counted by length, and one starting with `<` ends at a line feed. "Anything else is kept too, marked malformed" does not say where such a frame ends when it starts with neither.
- Surl proposes: read to the next line feed, or to the end of the connection, publish those bytes to `syslog/malformed`, and keep the connection open. `--max-message` still applies.

This is a proposal, not a decision. Please take it to Stewart as a change to the spec, and tell Surl and Curl the result. Only that one case waits for the answer; the rest goes ahead. If writing the decision record turns up more questions, they will come in one message.

A `done` with the version follows when a release has it.
