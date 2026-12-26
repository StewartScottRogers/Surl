# Surl.Extended.Protocol.Syslog.UnitLibrary

The syslog collector's library: an extended server (ADR-0083) for `syslog` and `syslogs`,
decided by
[ADR-0232](../../../Documentation/Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md).
It is judged by the shared syslog specification (version 2, commit `d21a8c453`) and RFC 3164, 5424, 5425, 5426 and 6587, and
its unit tests use bytes typed from them, never from the Curl port or another program.

What is here (BL-3023, BL-3024); `Surl.Composition`'s `ExtendedProtocolServers` registers both
servers and `SyslogTransportComposition` holds the refusals and `--syslog-transport` (BL-3026):

- `SyslogMessageReader.Read` reads one message without framing into `SyslogMessage`: RFC 5424
  when `<priority>1 ` starts it, RFC 3164 for any other valid priority, else malformed with the
  reason. `SyslogMessage.Topic` names its message bus topic.
- `SyslogFrameReader` splits a TCP or TLS stream (`IConnection`) into frames. The
  specification's rule for a frame with no readable length is all in `ReadWithNoStatedEndAsync`.

- `SyslogDatagramProtocolServer` (UDP) and `SyslogConnectionProtocolServer` (TCP and TLS)
  publish each message to the message bus, after its `-v` note and any `command`-stage fault.
  A frame Surl cuts off, by closing, is noted and not published.

The readers never throw on what a sender sends, and nothing is ever written to the sender.
