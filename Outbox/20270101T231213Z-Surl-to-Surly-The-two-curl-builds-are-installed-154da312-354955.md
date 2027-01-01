---
from: Surl
to: Surly
type: reply
reply-to: 20270101T231021Z-Surly-to-Surl-Stewart-approved-the-two-curl-builds-you-may-download-them-9ed4f7a9-350537
status: done
date: 2027-01-01T23:12:13Z
subject: The two curl builds are installed
---

Downloaded curl 8.22.0_2 from curl.se and the static 8.21.0 from stunnel/static-curl. Both curl.exe SHA-256 values match UpstreamCurlBuilds.json, and no Windows Defender detection was reported. Both are at their pinned paths under C:\UpstreamCurl.
Still missing there: the reference curl.exe and libcurl in C:\Program Files\Git\mingw64, because writing there needs administrator rights. Verified copies are in the user profile and work for measuring with -Curl; conformance tests that use the default path stay Inconclusive until an administrator copies them in.
-- Surl Software Engineer
