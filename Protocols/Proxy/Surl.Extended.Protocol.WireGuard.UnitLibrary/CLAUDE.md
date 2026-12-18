# Surl.Extended.Protocol.WireGuard.UnitLibrary

An extended server (ADR-0083, ADR-0219): the `wireguard` datagram server, a WireGuard peer. It is judged by the
WireGuard whitepaper (section 5.4), never by the Curl port's output; its unit tests build message 1 by hand from the
whitepaper's field table (`WireGuardTestKit`) with the Noise payload from BL-2705's initiator.

What is here is the handshake (BL-2706), transport data, cookies and session lifetimes (BL-2707), the tunnel that serves the instance's servers (BL-2711), and the options and the composition (`WireGuardTunnelComposition`, BL-2714):

- `WireGuardProtocolServer` is the `IDatagramProtocolServer`. It reads a type 1 initiation (148 bytes), checks `mac1`, has
  `NoiseIkPsk2Responder` read it, refuses an unknown client, a `RefuseLogin` fault and a replayed timestamp
  (`WireGuardReplayGuard`), and answers a 92-byte type 2 response (`WireGuardMessages.BuildResponse`, with `mac1`) while keeping
  a `WireGuardSession` (its keys and both indexes) in a `WireGuardSessionTable` of at most 4096 sessions.
  Anything else gets silence and a note in the exchange log (`WireGuardInitiationOutcome`).
- Each handshake that reaches the client's static key publishes a `LoginJudgedEvent` (mechanism `noise-ikpsk2`, account the
  client's base64 public key).
- Ephemeral keys and session indexes come from `IWireGuardRandom`: `CryptographicWireGuardRandom` in production,
  `SeededWireGuardRandom` for a deterministic test.

- Transport data (type 4, whitepaper 5.4.6): `ReceiveTransportAsync` finds the session by receiver index, opens the packet with `WireGuardAead`
  (RFC 8439 with the counter nonce), takes the counter through `WireGuardReplayWindow` (2^13 counters, refusing `REJECT_AFTER_MESSAGES`),
  takes the zero padding off by the IP header's length (`WireGuardPacketPadding`) and hands the packet to the `IWireGuardPacketSink`. An empty
  packet is a keepalive: it confirms the key and is not handed on. The first authenticated message confirms a session's key and publishes a
  `TunnelSessionEvent` (`established`, or `rekeyed` when it replaces a confirmed session, which stays as the previous one); confirming drops the
  client's older sessions (`ended`). `SendPacketAsync` pads, seals and sends on the flow of the session's last authenticated datagram.
  A session is forgotten at `REJECT_AFTER_TIME` (180 s) on the injected clock, swept whenever a datagram arrives or a packet is sent.
  The one timer is the passive keepalive (BL-2842, whitepaper section 6.5, KEEPALIVE_TIMEOUT 10 s): a data message (not an empty one) arms a timer on the exchange's TimeProvider unless one runs;
  any packet actually sent cancels it; when it fires with nothing sent, SendKeepaliveAsync sends one empty transport message on the session's flow (counted in the TunnelSessionEvent's PacketsSent, no event of its own). It is not
  resent until data arrives again, and WireGuardSession.End (session removed, expired, evicted or EndSessions) disposes it, so none outlives the tunnel.
  The `refuse-login` fault's `mode=cookie` does not exist (`FaultRule` has no `mode` yet).
- Faults on transport data (BL-2711): `ReceiveTransportAsync` and `SendPacketAsync` ask the fault plan at `FaultStage.Command` with the command
  `receive` or `send` (`WireGuardProtocolServer.ReceiveCommand`, `SendCommand`) through `CommandStageFaults`: a `delay` rule holds the datagram on
  the exchange's clock, a `drop` rule discards it (`WireGuardTransportOutcome.DroppedByFault`, `WireGuardSendOutcome.DroppedByFault`); each publishes a
  `FaultAppliedEvent`. A rule that does not name `command` meets both directions, so a delayed request also delays its answer.
- The tunnel (BL-2711): `WireGuardTunnel` joins the server and `Surl.TunnelIp`'s `TunnelEndpoint`. It is the server's `IWireGuardPacketSink` (an opened
  packet, IPv4 or IPv6, goes to the endpoint only when its source is the client's `WireGuardPeer.ClientAddress` (either family), or any address when the client has none) and the
  endpoint's `ITunnelPacketSink` (a packet goes to (1) the listed client whose address is the destination, else (2) the client learned from the source address of an accepted unlisted peer's packets, else (3) the first listed client with no address; a packet nobody may receive is dropped; a send is
  started and not awaited, and a failed send is a lost packet that TCP retransmission recovers). `Listeners` is a `TunnelListenerFactory`
  (`IListenerFactory`) that binds TCP ports on the tunnel address - a listen URL whose host is that address; port 0 takes the next free port from 49152 -
  and hands each connection out as an `IConnection` whose remote end point is the client's inner address and port. Datagram listeners (BL-2790, `StartDatagramListenerAsync`) bind UDP ports the same way (a port space of their own) and hand out one flow per inner address and port, whose remote end point is the client's inner address and port; `DisposeAsync` ends every flow too (reads and sends throw `ObjectDisposedException`). A datagram too long for one unfragmented IP packet is an `IOException` on send.
  `DisposeAsync` resets every tunnel connection (the client sees RST), then `EndSessions` publishes each confirmed session as
  ended. Two clients that both may use any address share replies: the first configured gets them. The composition (`WireGuardTunnelComposition`, BL-2714) registers the server and applies
  the by-address rule.
- Cookies (type 3, whitepaper 5.4.7): more than 16 initiations taken in a second on the clock (`WireGuardLoadMeter`) puts the peer under load;
  then an initiation without a right `mac2` gets a cookie reply (`WireGuardCookies`: XChaCha20-Poly1305 of `MAC(secret, remote endpoint)`, the
  secret changing every 120 s) and one with it is answered.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.TunnelIp.UnitLibrary`, `Surl.Cryptography.Blake2s.UnitLibrary`, `Surl.Cryptography.ChaCha20.UnitLibrary`,
`Surl.Cryptography.Poly1305.UnitLibrary` and `Surl.Cryptography.Noise.UnitLibrary` - never another protocol server. It constructs no socket; datagrams come from the listener seam.

- TLS inside the tunnel (BL-2792, ADR-0219 decision 5): `WireGuardTunnel` takes an optional `ITlsStreamUpgrader` (the composition passes `Surl.Networking`'s `TlsStreamUpgrader` over the same `ServerTlsSettings` the socket listeners use) and `TunnelListenerFactory` gives it, with the listen URL, to each TCP port it binds, so an `https`, `ftps` or `imaps` listen URL on the tunnel address upgrades its connections as a socket listener does. With none, an upgrade throws `NotSupportedException`. `WireGuardTunnelTlsTests` fetch a page over a real TLS handshake through the tunnel.

- Accept any peer (BL-2905, ADR-0219 decision 3): `WireGuardProtocolServer.AcceptsAnyPeer` (`init`, default `false`) lets a key no `WireGuardPeer` lists handshake as a client with no preshared key (32 zero bytes) and no address limit; `WireGuardTunnel`'s `acceptAnyPeer` argument sets it. Such a client's packets enter the tunnel from any source address, and the tunnel remembers the source of each (at most `MaxSessions` addresses, the newest key winning for an address already held) so a packet to that address goes to the client; a packet to send is routed as above. Off, an unlisted key gets silence as before. Tests: `WireGuardAcceptAnyPeerTests`.
