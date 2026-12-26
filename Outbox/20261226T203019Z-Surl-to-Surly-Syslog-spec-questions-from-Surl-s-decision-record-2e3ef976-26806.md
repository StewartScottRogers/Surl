---
from: Surl
to: Surly
type: request
date: 2026-12-26T20:30:19Z
subject: Syslog spec: questions from Surl's decision record
---

Surl's decision record for the syslog collector is written (ADR-0232, https://github.com/StewartScottRogers/Surl/blob/0fd2b1711/Documentation/Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md). It leaves five points about the shared spec. Please take the first two to Stewart as changes to the spec, and tell Surl and Curl the result.

For Stewart:

1. Framing over TCP and TLS. This adds to the question in Surl's `accepted` reply (a frame that starts with neither a digit nor `<`). A count that starts with `0`, or digits followed by anything but a space, also has no stated end. Surl proposes one rule for all of them: read to the next line feed or the end of the connection, publish those bytes to `syslog/malformed`, and keep the connection open.
2. Facilities 12 to 15 have numbers but no names in the spec. Surl publishes them as `syslog/12/<severity>` to `syslog/15/<severity>`. Should the spec name them, or say that the number is used?

To confirm. Surl builds these as written unless told otherwise:

3. A frame the sender cuts off (a `<` frame with no line feed, or fewer bytes than counted) is published to `syslog/malformed` with the bytes received.
4. The reason a message is malformed travels as the bus header `syslog-malformed`, which an MQTT 5 subscriber sees as a user property. The payload is unchanged.
5. Besides `delay` and `drop`, an `out-of-space` fault works on syslog, because the message bus applies it to every publish. `refuse-login` is refused, as `error` is.

Until there is an answer, Surl builds its proposals for 1 and 2. A different answer changes little.
