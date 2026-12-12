# Surl.Extended.Protocol.WireGuard.UnitLibrary

An extended server (ADR-0083, ADR-0219): the `wireguard` datagram server, a WireGuard peer. It is judged by the
WireGuard whitepaper (section 5.4), never by the Curl port's output; its unit tests build message 1 by hand from the
whitepaper's field table (`WireGuardTestKit`) with the Noise payload from BL-2705's initiator.

What is here so far is the handshake (BL-2706) and transport data, cookies and session lifetimes (BL-2707); the user-space IP endpoint, the fault rules and the options are later tasks' (BL-2708 to BL-2712):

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
  A session is forgotten at `REJECT_AFTER_TIME` (180 s) on the injected clock, swept whenever a datagram arrives or a packet is sent; no timer runs.
  Not here yet: the passive keepalive (a keepalive 10 s after receiving data with nothing to send) and the `drop` and `delay` faults, which
  need the IP endpoint (BL-2711), and the `refuse-login` fault's `mode=cookie` (`FaultRule` has no `mode` yet).
- Cookies (type 3, whitepaper 5.4.7): more than 16 initiations taken in a second on the clock (`WireGuardLoadMeter`) puts the peer under load;
  then an initiation without a right `mac2` gets a cookie reply (`WireGuardCookies`: XChaCha20-Poly1305 of `MAC(secret, remote endpoint)`, the
  secret changing every 120 s) and one with it is answered.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Cryptography.Blake2s.UnitLibrary`, `Surl.Cryptography.ChaCha20.UnitLibrary`,
`Surl.Cryptography.Poly1305.UnitLibrary` and `Surl.Cryptography.Noise.UnitLibrary` - never another protocol server. It constructs no socket; datagrams come from the listener seam.
