# OAuth 2.0 request fixtures (BL-2631)

Requests recorded from upstream curl 8.21.0, the win-x64 build pinned in `UpstreamCurlBuilds.json`
(SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`), with `Record-CurlExchange.ps1`,
on 2026-12-11. Never from the Curl port (ADR-0003). Each folder holds the recorder's four files; every case exited 0.
The canned answer was `HTTP/1.1 200 OK` with a two-byte JSON body. The files are embedded resources of
`Surl.Conformance.UnitTests`; `.gitattributes` keeps git from rewriting their CRLF line endings.

| Folder | `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `oauth2-token-basic` | `-sS -u app:s3cret -d grant_type=client_credentials <url>/oauth2/token` | `POST`, `Authorization: Basic YXBwOnMzY3JldA==`, `Content-Type: application/x-www-form-urlencoded`, body `grant_type=client_credentials` |
| `oauth2-token-body` | `-sS -d grant_type=client_credentials -d client_id=app -d client_secret=s3cret <url>/oauth2/token` | `POST`, no `Authorization`, the same content type, body `grant_type=client_credentials&client_id=app&client_secret=s3cret` |
| `oauth2-bearer-call` | `-sS --oauth2-bearer tok-0123456789_abc-DEF <url>/hello.txt` | `GET`, `Authorization: Bearer tok-0123456789_abc-DEF` |

The `Host` field names the recorder's port; the test replaces it with surl's.
