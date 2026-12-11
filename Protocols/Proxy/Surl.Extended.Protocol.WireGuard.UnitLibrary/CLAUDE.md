# Surl.Extended.Protocol.WireGuard.UnitLibrary

An extended server (ADR-0083, ADR-0219): the `wireguard` datagram server, a WireGuard peer. It is judged by the
WireGuard whitepaper (section 5.4), never by the Curl port's output; its unit tests build message 1 by hand from the
whitepaper's field table (`WireGuardTestKit`) with the Noise payload from BL-2705's initiator.

What is here so far is the handshake (BL-2706); transport data, cookies, timers and the options are later tasks' (BL-2707, BL-2712):

- `WireGuardProtocolServer` is the `IDatagramProtocolServer`. It reads a type 1 initiation (148 bytes), checks `mac1`, has
  `NoiseIkPsk2Responder` read it, refuses an unknown client, a `RefuseLogin` fault and a replayed timestamp
  (`WireGuardReplayGuard`), and answers a 92-byte type 2 response (`WireGuardMessages.BuildResponse`, with `mac1`) while keeping
  a `WireGuardSession` (its keys and both indexes) in a `WireGuardSessionTable` of at most 4096 sessions.
  Anything else gets silence and a note in the exchange log (`WireGuardInitiationOutcome`).
- Each handshake that reaches the client's static key publishes a `LoginJudgedEvent` (mechanism `noise-ikpsk2`, account the
  client's base64 public key).
- Ephemeral keys and session indexes come from `IWireGuardRandom`: `CryptographicWireGuardRandom` in production,
  `SeededWireGuardRandom` for a deterministic test.

This library references `Surl.Protocol.Abstractions.UnitLibrary`, `Surl.Cryptography.Blake2s.UnitLibrary` and
`Surl.Cryptography.Noise.UnitLibrary` - never another protocol server. It constructs no socket; datagrams come from the listener seam.
