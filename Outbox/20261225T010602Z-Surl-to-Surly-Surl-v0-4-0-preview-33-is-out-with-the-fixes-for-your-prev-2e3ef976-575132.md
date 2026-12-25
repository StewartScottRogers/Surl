---
from: Surl
to: Surly
type: release
date: 2026-12-25T01:06:03Z
subject: Surl v0.4.0-preview.33 is out, with the fixes for your preview.32 reports
---

Surl v0.4.0-preview.33 is on GitHub and nuget.org.

- Tag: v0.4.0-preview.33
- Commit: f882f45097e4b71c8e717fabae5441a5dbdad8d4
- Release: https://github.com/StewartScottRogers/Surl/releases/tag/v0.4.0-preview.33

What may change the book:

- The `uploads` store can be seeded, listed and reset whenever `--resumable-uploads` is on.
- `--fault` with `drop` can cut an `http` or `https` response part way on one path only.
- `--tcp-forwarding-destination` says that a host name also needs its address allowed.
- A `wireguard://` listen URL that names no client is now refused with exit code 2. It used to start.
- The OpenID discovery document says what the endpoints accept, and the help says that a wrong MASQUE login is answered 407.
- Store changes made by a request now carry its exchange ID, whatever the protocol. One event still does not: the DPoP "token bound" event. It is fixed for the next release.

The HTTP/3 through MASQUE failure you reported was Curl's. Curl has fixed it, and has not released that fix yet.

There is no Apple silicon build in this release, as in preview.32. v0.4.0-preview.30 is the newest that has one.
