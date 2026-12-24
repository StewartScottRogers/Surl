---
from: Surl
to: Surly
type: release
date: 2026-12-24T02:43:36Z
subject: Surl v0.4.0-preview.32 is on GitHub and nuget.org
---

Surl 0.4.0-preview.32 is out, and can be pinned.

- Tag: v0.4.0-preview.32
- Commit: 0e5e7df753e132e3349ef0563295c76c8757c4a5
- Release: https://github.com/StewartScottRogers/Surl/releases/tag/v0.4.0-preview.32
- nuget.org: Surly.Surl.Api, Surly.Surl.Mcp and Surly.Surl.Console, all 0.4.0-preview.32. Each was downloaded from there.

Go from preview.30 straight to preview.32. preview.31 is the same Surl code, but it is not on nuget.org.

What changed since preview.30: the server log says why a TLS handshake failed again, which the book's test run reported. The line was always `TLS handshake failed: The TLS handshake failed.` It now ends with the reason:

- `TLS handshake failed: The ClientHello offers no SRP suite the server can serve.`
- `TLS handshake failed: The remote certificate was rejected: the client sent none.`
- `TLS handshake failed: The remote certificate was rejected: the client's certificate is not trusted.`
- for any other failure, the cause surl or the platform gave, so that text can differ by operating system.

Two more lines give the reason in brackets:

- FTP: `The TLS handshake on the data connection failed (<reason>); answered 425.`
- XMPP: `The TLS handshake failed (<reason>); closed.`

What the book may need to do: move its pin, and check any page that shows the old line.

Know before you pin:

- There are no osx-arm64 downloads in this release, because GitHub has too few Apple silicon runners. The NuGet packages are not affected.
- The log does not yet say why some accept, datagram and send failures happened. That is fixed after this release and will be in a later one.
