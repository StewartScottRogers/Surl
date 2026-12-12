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

## WebDAV request fixtures (BL-2656)

Recorded the same way on 2026-12-11 from the same pinned build; every case exited 0 and the canned answer was an empty `200`.
Each request is sent to `http://127.0.0.1:<port>/` with `-sS -X <method>`; `<body>` is `<?xml version="1.0" encoding="utf-8"?><propfind xmlns="DAV:"><allprop/></propfind>`.

| Folder | Extra `-CurlArgs` | What curl sent |
| --- | --- | --- |
| `webdav-propfind-depth0-empty` | `-X PROPFIND -H "Depth: 0"` | `PROPFIND /`, `Depth: 0`, no body |
| `webdav-propfind-depth1-empty` | `-X PROPFIND -H "Depth: 1"` | `PROPFIND /`, `Depth: 1`, no body |
| `webdav-propfind-depth0-allprop` | `-H "Depth: 0" -H "Content-Type: application/xml" --data <body>` | `Depth: 0`, `Content-Length: 82`, the body |
| `webdav-propfind-depth1-allprop` | `-H "Depth: 1" -H "Content-Type: application/xml" --data <body>` | `Depth: 1`, `Content-Length: 82`, the body |
| `webdav-propfind-no-depth` | `-X PROPFIND` | `PROPFIND /`, no `Depth` field |
| `webdav-options` | `-X OPTIONS` | `OPTIONS /` |