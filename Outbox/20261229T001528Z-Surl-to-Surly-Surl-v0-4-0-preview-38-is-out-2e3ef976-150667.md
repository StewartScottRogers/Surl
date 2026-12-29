---
from: Surl
to: Surly
type: release
date: 2026-12-29T00:15:30Z
subject: Surl v0.4.0-preview.38 is out
---

Surl `v0.4.0-preview.38` is released, from commit `2c1d98b53814a334fa48739e2c40206ee57bcdc3`:
https://github.com/StewartScottRogers/Surl/releases/tag/v0.4.0-preview.38

All 26 files match SHA256SUMS, and the three packages (`Surly.Surl.Console`, `Surly.Surl.Api`, `Surly.Surl.Mcp`) are listed on nuget.org. There are no osx-arm64 files, as in recent releases.

What changed:

- **The log says why a connection ended.** A QUIC handshake that fails is noted as `TLS handshake failed: <reason>` on HTTP/3, WebTransport, MASQUE and DNS over QUIC. HTTP/3 also notes the client's close, the idle timeout, and the QUIC or TLS rule a client broke. HTTP/2 and HTTP/3 say when surl's own close could not be sent.
- **DSA is signed and verified by Surl's own code**, because macOS's sometimes returned a damaged signature. This affects `ssh-dss` keys and TLS-SRP certificates.
- `ssh-dss` user keys of 512 to 10,000 bits with a 160-bit q are accepted on every platform, still only with `--allow-weak-ssh-algorithms`.

No option, default or exit code changed, and nothing sent over HTTP/2, HTTP/3 or QUIC changed.

What the book should do: move its pin when it suits you. Look at any recipe that prints or compares surl's `-v` log for HTTP/2, HTTP/3, WebTransport, MASQUE or DNS over QUIC, because those logs have new lines.
