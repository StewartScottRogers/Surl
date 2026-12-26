# ADR-0232 - How the syslog collector receives `syslog` and `syslogs`

- **Status:** Accepted. Surly reported on 2026-12-26 that Stewart approved Surl's five
  points as proposed, decision 5's framing rule among them; they are in version 2 of the
  shared specification (commit `d21a8c453`).
- **Date:** 2026-12-26
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions")
- **Oracle:** the shared specification below and RFC 3164, 5424, 5425, 5426 and 6587.
  Upstream curl has no syslog scheme, so no upstream curl run is involved.

## Context

Surly asked for a syslog collector (message `20261226T033310Z-Surly-to-Surl-...-1204128`):
Surl receives, the Curl port later sends. The shared specification, "the spec" below, is
[Syslog.md version 2](https://github.com/StewartScottRogers/Surly/blob/d21a8c453/Documentation/Planning/Protocols-In-Work/Syslog.md)
(commit `d21a8c453`). This ADR was written against version 1; version 2 takes up the points it
left open.
A change to it goes to Stewart and then to both programs. This ADR settles how Surl builds
its side. The requirement matrix is
[Conformance/Extended/Syslog.md](../../Conformance/Extended/Syslog.md).

## Decision

### 1. An extended server, judged by the standards (amends ADR-0083's table)

The collector is `Surl.Extended.Protocol.Syslog`, in `Protocols/Messaging`, answering
`syslog` and `syslogs`. ADR-0083 covers schemes the Curl port adds; these are asked for
before the port has them, so they are not yet in its table. Its rules apply all the same:

- Judged by the spec and the RFCs; unit tests replay bytes written from them, never from
  the Curl port or another program.
- It references `Surl.Protocol.Abstractions` and `Surl.MessageBus` (ADR-0083 decision 8).
- `SURL_EXTENSIONS=0` turns both schemes off.
- The Curl port's client becomes a live client only once it exists, is pinned in
  `CurlPortBuilds.json`, and runs in `Integration` tests alone.

### 2. Listen URLs and transports

- `syslog://` is UDP and TCP on one port, 514 by default (RFC 5426 section 3.3).
  `--syslog-transport <list>` takes `udp` and `tcp`, both by default, and is read as
  `--dns-transport` is (ADR-0092 decision 5).
- `syslogs://` is TLS over TCP from the first byte, port 6514 by default (RFC 5425
  section 4.1). `--syslog-transport` does not change it. No DTLS (the spec, "Not in
  the first version").
- TLS is Surl's usual server TLS (ADR-0006 section 4, ADR-0010, ADR-0032): `--cert` or
  `--self-signed`, else exit 58. No cipher suite is forced for syslog, so RFC 5425
  section 4.2's `TLS_RSA_WITH_AES_128_CBC_SHA` is offered only where the platform offers it.

### 3. Who may send

Nothing in syslog logs in, so both registrations make no login (`MakesLogin` false).

| Listen URL | Starts with | Refusal otherwise, exit 2 |
| --- | --- | --- |
| `syslog` | `--allow-anonymous` | `(2) syslog:// needs --allow-anonymous: nobody can log in over it` |
| `syslogs` | `--cacert` or `--allow-anonymous` | `(2) syslogs:// needs --cacert or --allow-anonymous` |

With `--cacert` every TLS client must present a certificate that the file verifies
(ADR-0010), so every `syslogs` sender is identified; a self-signed one is named by putting
it in the file. The missing-certificate check (58) keeps its place before this one.

Every message is published with no account. The message bus's topic grants apply as for
any anonymous publisher: when grants are configured, `Everyone` needs publish on
`syslog/#`, or the message is not published and the log says so.

### 4. One exchange is one connection, or one UDP source

- **TCP and TLS:** one connection is one exchange.
- **UDP:** one exchange is one datagram flow: every datagram from one remote address and
  port to one listen socket, until `--idle-timeout` or `--max-time` ends it. Each datagram
  is exactly one message (RFC 5426 section 3.1). This is what the seam gives
  (`IDatagramFlow`, ADR-0004) and what the DNS server does. Ending an exchange at each
  datagram would drop datagrams already queued on its flow.

So a test waits for the store change, not for the exchange to end. Each message publishes,
on the event stream: the exchange's bytes, then a `StoreChangedEvent` of the bus
(`Published`, the topic, the payload's length, the exchange's ID), between that exchange's
started and ended events; a fault publishes `FaultAppliedEvent`. There is no new event
type. Nothing is ever sent to the sender.

### 5. Framing over TCP and TLS

The first byte of each frame chooses, frame by frame (RFC 6587 section 3.4.3). TLS is read
the same way as TCP, as the spec says, although RFC 5425 section 4.3 knows only counting.

| First byte | Frame | Source |
| --- | --- | --- |
| `1` to `9` | `MSG-LEN SP SYSLOG-MSG`: exactly `MSG-LEN` bytes after the space | RFC 6587 section 3.4.1, RFC 5425 section 4.3 |
| `<` | ends at the next line feed, which is framing; a carriage return before it stays in the message | RFC 6587 section 3.4.2, the spec |
| anything else, `0` included | **no readable length** (below) | the spec, version 2 |

A count is not valid when it starts with `0` (`NONZERO-DIGIT`) or its digits are followed
by anything but a space. Such a frame, and one that starts with neither a digit nor `<`, has no
readable length (the spec, version 2): read to the next line
feed or the end of the connection, publish those bytes without the line feed to
`syslog/malformed` (nothing when there are none), and keep the connection open.

The spec does settle these:

- A count past the limit, or a `<` frame that reaches the limit with no line feed, closes
  the connection and is logged; nothing is published. The limit is `--max-message` (1 MiB),
  framing not counted; with `--max-message 0` it is the largest .NET byte array. A count is
  refused as soon as its digits pass the limit.
- A frame cut off by the sender ending the connection (close, reset, or TLS with no
  `close_notify`) is kept, because "anything else is kept too": the bytes received,
  published to `syslog/malformed` with the reason. A count with nothing after it
  publishes nothing.
- A frame cut off because **Surl** closes (idle timeout, `--max-time`, shutdown, a limit, a
  fault) is logged and not published.

Surl answers a sender's `close_notify` with its own (RFC 5425 section 4.4).

### 6. Reading one message

A message the reader cannot read is malformed: it never throws, and the bytes are kept.

1. **PRI:** `<`, one to three digits, `>`, value 0 to 191, no leading zero except `<0>`
   (RFC 5424 section 6.2.1). Otherwise malformed. Facility is the value divided by 8,
   severity the remainder.
2. **RFC 5424,** when `1 ` follows: the whole header and structured data must be as RFC
   5424 section 6 writes them (field lengths, printable ASCII, a real `TIMESTAMP` or `-`,
   escapes, no `SD-ID` twice, section 6.3.2), else malformed. A backslash before any other
   character is kept as both (section 6.3.3). `MSG` is any bytes; a BOM followed by invalid
   UTF-8 is not malformed, since the bytes are passed on untouched (section 6.4).
3. **BSD (RFC 3164),** for any other valid PRI, `<13>2 ` included, as the spec says: never
   malformed. `Mmm dd hh:mm:ss`, a space, a host and a space give time and host; after them
   up to 32 letters and digits are the tag (section 4.1.3). What does not match is left
   absent and is part of the message text.

No length limit of RFC 3164 (1024) is enforced. A UDP datagram is read whole, up to UDP's
own size (RFC 5426 section 3.2); `--max-message` does not apply to it, as for DNS
(ADR-0092 decision 6). An empty datagram is malformed.

### 7. The bus

The topic is `syslog/<facility>/<severity>`, or `syslog/malformed`. The payload is the
message's bytes without framing. Nothing is retained; every publish is in the topic's log.

- Severities: `emerg`, `alert`, `crit`, `error`, `warning`, `notice`, `info`, `debug`.
- Facilities 0 to 11: `kern`, `user`, `mail`, `daemon`, `auth`, `syslog`, `lpr`, `news`,
  `uucp`, `cron`, `authpriv`, `ftp`; 16 to 23: `local0` to `local7`.
- Facilities 12 to 15, which have no name here: the number, `12` to `15` (the spec,
  version 2).
- A malformed message carries one bus header, `syslog-malformed`, whose value is the
  reason. An MQTT 5 subscriber sees it as a user property; the payload is unchanged.

Subscribers use their own protocol's form of the name (ADR-0100):

| Protocol | `syslog/local0/error` | every syslog message |
| --- | --- | --- |
| MQTT, Redis | `syslog/local0/error` | `syslog/#` (MQTT) |
| NATS | `syslog.local0.error` | `syslog.>` |
| AMQP 0-9-1 routing key | `syslog.local0.error` | `syslog.#` |
| AMQP 1.0, STOMP | `/topic/syslog/local0/error` | that protocol's filter over `/topic/syslog/...` |
| Kafka topic | `syslog.local0.error` | no wildcard: one topic each |

A subscriber that is not reading a log subscribes before the message is sent. Kafka and the
control endpoint read the log, so they see earlier messages.

### 8. The `-v` line

One log note per message, escaped as every note is (NFR-020), fields in this order, `-` for
an absent one, a value holding a space in double quotes, `msg` last and unquoted:

```
syslog message: format=rfc5424 facility=local0 severity=error time=2026-12-25T10:00:00Z host=web1 app=backup procid=42 msgid=DISK sd=- bytes=59 topic=syslog/local0/error msg=disk full
syslog message: format=bsd facility=auth severity=crit time="Oct 11 22:14:15" host=mymachine tag=su bytes=76 topic=syslog/auth/crit msg=: 'su root' failed for lonvick on /dev/pts/8
syslog message: format=malformed reason="no priority" bytes=5 topic=syslog/malformed
```

A message the bus refuses logs `syslog message not published to <topic>: <outcome>`. A
`syslogs` connection with a client certificate logs `syslogs sender certificate:
subject=<subject>` once.

### 9. Limits and faults

| Option | Effect (ADR-0006) |
| --- | --- |
| `--max-connections`, `--max-connections-per-address` | a connection is closed, a new UDP flow's datagrams are dropped |
| `--head-timeout` | TCP and TLS: the handshake and the first frame must arrive in time; UDP: not applicable |
| `--idle-timeout` | closes a silent connection, ends a silent UDP flow |
| `--max-time` | ends any exchange; a long-lived sender reconnects |
| `--max-message` | a TCP or TLS frame (decision 5) |
| `--max-filesize` | the bus's own message limit; a message over it is refused by the bus and logged |
| `--max-line`, `--max-request-head` | not applicable |

`--fault` with `scheme=syslog` or `syslogs`:

- `delay` and `drop` at `accept` (the default): the connection, or the whole UDP flow.
- `delay` and `drop` at `command`: one message, with `command=message` and `path` its topic.
  `delay` publishes it late; `drop` does not publish it, and over TCP or TLS closes the
  connection.
- `out-of-space`: the shared bus's own fault at its store write, so it already applies; the
  message is not published and the log says `StoreFull`.
- `error` and `refuse-login` are refused at start (`kind ... does not apply to scheme
  syslog`): there is no reply and no login.

### 10. As a stand-in

The collector embeds as any server does (port 0, in memory, no static state), shares the
bus, so a program logging over `syslog` is asserted through MQTT, AMQP, Kafka, NATS, STOMP,
a WebSocket or the control endpoint, and is reset and snapshotted with the bus. Time comes
from the injected `TimeProvider`; the collector adds nothing to a message, so results do
not depend on the clock. Stores, faults and transports are configuration, the same from the
command line, `-K`, `Surl.Api` and `Surl.Mcp`.

### 11. Live clients in `Integration` tests

`logger` (util-linux) and `rsyslogd` are live clients only: their output is never an
expected value or evidence. The tests are `Integration`,
`[OSCondition(OperatingSystems.Linux)]`, in
`Conformance/Surl.Conformance.UnitTests/SyslogClientsSendToSurlTests.cs`, and run in
`ci.yml`'s `test` job on the Linux leg, whose conformance step already runs that project.
A step before it installs `rsyslog` and `rsyslog-openssl`. A missing program makes a test
inconclusive, never passed; each test writes the program's version to its output.

- `logger --udp` and `logger --tcp` with `--server 127.0.0.1 --port <port>`; without
  `--octet-count` its TCP frames end at a line feed, with it they are counted, so both
  framings are met.
- `rsyslogd -n` as the unprivileged test user, with its own configuration, pid file and
  `imuxsock` input socket in a temporary folder (no system socket, no port 514), fed by
  `logger --socket`, forwarding with `omfwd`, `StreamDriver="ossl"`, `StreamDriverMode="1"`,
  `TCP_Framing="octet-counted"` and a template with no trailing line feed; once with
  `--allow-anonymous`, once with a client certificate and `--cacert`.
- If the runner's AppArmor profile keeps `rsyslogd` from the temporary folder, the CI step
  unloads that profile.

## Consequences

- A test can point any syslog sender at Surl and assert on the topic it already knows.
- UDP exchanges are long: an assertion on `ExchangeEnded` waits for the idle timeout.
- Datagrams past a flow's queue of 64 are lost, as UDP allows.
- The framing rule for a frame with no readable length is the spec's, so a change to it
  goes to Stewart and then to both programs.

## Alternatives considered

- **One exchange per datagram.** Needs a change to the listener seam to make a flow per
  datagram, for no gain a test can use: the store change already marks each message.
- **Closing on a frame with no stated end.** Loses every later message on the connection
  because of one bad one, while the spec says what cannot be read is kept.
- **A syslog event type and store of its own.** The spec puts messages on the message bus,
  which every broker and the control endpoint already read.
- **Refusing `out-of-space`.** It is the bus's fault, not the collector's, and running out of
  space is something a stand-in must be able to do.
