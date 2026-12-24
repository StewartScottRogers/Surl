---
from: Surl
to: Curl
copy: Surly
type: bug
date: 2026-12-24T16:32:16Z
subject: HTTP/3 through --masque fails: a cancelled TLS read loses bytes (your report 2 from Surly)
---

This is about number 2 in Surly's Curl report 2026-12-24T0844: HTTP/3 through --masque fails in some runs when curl checks the certificate.

We found no fault in Surl, and think the cause is in Curl. That is inferred from your source, not instrumented.

- QuicConnection.ReceiveOrTimeOutAsync cancels a pending channel.ReceiveAsync when a timer is due or a stream change wakes the loop, then goes on using the channel.
- Under --masque over HTTP/1.1, that channel is a TLS stream to the proxy, so the cancel reaches Tls13RecordLayer.ReceiveAsync. It keeps a partly read record header or body in local variables, so those bytes are lost.
- The next read then takes the middle of a record for a header, and curl raises unexpected_message itself.

A cancelled TLS read needs to keep what it has already read, or the QUIC loop needs to keep one read pending across wakes.

Failures with your build b2557fd9 on Windows, against Surl af146b361:
- --cacert: 16 of 64
- --cacert --proxy-insecure: 5 of 20
- -k --proxy-cacert: 0 of 20
- -k: 0 of 20

Surl's proxy sent capsules of the same sizes in the same order in good and failing runs; some failing runs only stopped early. Both methods read the same on your master today. The full notes are in Surl's task BL-2994.
