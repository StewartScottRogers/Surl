# ADR-0214 — The HTTP server serves compression dictionaries: `--compression-dictionary`, `Use-As-Dictionary`, `dcb` and `dcz`

- **Status:** Accepted
- **Date:** 2026-12-11
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-11, in BL-2668, from the Surly
  book's request list (`Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4,
  recipe `compression-dictionary-receive-a-dictionary-compressed-response` and its C# and agent twins).
- **Builds on:** [ADR-0210](ADR-0210-how-surl-serves-what-only-the-curl-ports-client-options-ask-for.md) (kind A, the oracle,
  opt-in, the three hosts, the five stand-in answers), [ADR-0003](ADR-0003-upstream-curl-is-surls-only-oracle.md),
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) (stand-in principles, faults),
  [ADR-0200](ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md) (a store is an `ISurlStore`),
  [ADR-0209](ADR-0209-surl-adds-response-header-fields-per-path.md) (`--add-header`),
  [ADR-0220](ADR-0220-the-http-server-serves-a-server-sent-events-stream.md) (the model for shape).
- **Amends:** nothing. ADR-0002 decision 3's table is not changed: `Surl.Protocol.Http` already references `Surl.Compression`.
- **Acted on by:** BL-2669 (marking and matching), BL-2670 (the two codings), BL-2671 (`--compression-dictionary`), BL-2672
  (`Surl.Api`, `surl-mcp`), BL-2673 (`--aihelp`), BL-2674 (upstream curl pin), and the tasks this ADR files (decision 11).
- **Oracle:** the specification, RFC 9842 (Compression Dictionary Transport), with RFC 9110 for `Vary` and content coding,
  RFC 8941 for the field syntax and RFC 9841 (Shared Brotli) and RFC 8878 (Zstandard) for the streams. Pinned upstream curl
  8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) lists no
  dictionary option, and its `--compressed` offers no `dcb` or `dcz`. It sends `Available-Dictionary` and
  `Accept-Encoding: dcb, dcz` with `-H`, reads `Use-As-Dictionary` with `-D`, and writes the encoded body as is with `-o`;
  BL-2674 measures it with `Record-CurlExchange.ps1`. No byte of upstream curl is pinned by this ADR. The Curl port is not
  evidence.
- **Verified in part.** The RFC text was first read on 2026-12-11 through a summarising fetch tool, and is marked below
  **(RFC, unverified)** where a byte or limit matters. BL-2669 then read the whole file `rfc-editor.org/rfc/rfc9842.txt`
  (35,626 bytes, downloaded to disk and read in full); **Amendment 1 at the end** says which points it settled and where this
  ADR was wrong. Still unverified, for BL-2670: whether a plain (non-Shared) Brotli stream is a valid `dcb` body (RFC 9841
  was not read), and the URL Pattern standard's own rules, which RFC 9842 only cites.

## Context

Read from source on 2026-12-11:

- `HttpRequestAnswerer` decides every answer for HTTP/1.x, HTTP/2 and HTTP/3 (ADR-0081 decision 8). A file comes from the
  content store, the one store `--directory`, `--content`, `put_file`, FTP, SFTP and the like share (ADR-0171).
- `Surl.Compression` has `ZstdFrameEncoder.Encode(ReadOnlySpan<byte>)` and `ZstdFrameDecoder.Decode(input, outputBound)`. Both
  are hand-built and keep no history before the first input byte, and the decoder refuses a frame that names a dictionary
  id (`ZstdFrameDecoder.cs`). A raw-prefix dictionary (RFC 9842's dictionary is a blob of bytes, `type` `raw`) is the dictionary's
  bytes used as history before the input, with no `Dictionary_ID`.
- The BCL `BrotliEncoder` and `BrotliDecoder` on .NET 10.0.16 have constructors `(quality, window)` only; no member takes a
  dictionary (checked by reflection, 2026-12-11). Brotli's compound-dictionary prefix is therefore unreachable through the
  BCL, in both directions.
- `--add-header` (ADR-0209) adds response fields per path, so `Cache-Control` for a dictionary is a test's choice.

## Decision

### 1. Placement (kind A, no new library)

The code is in `Surl.Protocol.Http.UnitLibrary` (`CompressionDictionaryRules`, the rule list and URL-pattern matcher;
`CompressionDictionaryAnswer`, the coding) and, for the codings, in `Surl.Compression.UnitLibrary` (decision 4). Kind A:
`SURL_EXTENSIONS=0` does not turn it off (ADR-0210 decision 4). A dictionary is a **file of the content store**, so the
dictionary and the page it compresses are the same store every protocol reads and writes.

### 2. The option and its grammar (BL-2671)

`--compression-dictionary <path>[;match=<pattern>][;match-dest=<dest>[,<dest>...]][;id=<text>]`, repeatable (at most 16, past
it exit 2), in the categories `http`, `compression` and `testing`, and a `-K` file line `compression-dictionary`. Left of the
first `;`, the dictionary's **path** in the served content: it must start with `/`, with no `*`, `?`, `#`, space or control
character, and a `;` or `=` in it written percent-encoded; it is not repeated. Each following `;key=value` is one of:

- `match` (RFC 9842 2.1.1, required by the RFC): a URL Pattern **pathname** pattern **(RFC, unverified)**, absolute or relative
  to the dictionary's directory. The supported subset is: literal characters, `*` (any run of characters, `/` included) and
  `:name` (one non-empty path segment). Every other pattern syntax (regular-expression groups, `{}`, `+`, `?` modifiers, a
  query or fragment) is **refused at start**, as the RFC does not support regular expressions: exit 2,
  `surl: option --compression-dictionary: match: <reason>`. **Omitted, `match` is `/*`** (the whole site), so a test that
  names a file gets a working dictionary; the option writes it into the field, so the answer always says what it matched.
- `match-dest`: a comma list of the request destinations of the Fetch standard (`document`, `frame`, `iframe`, `script`,
  `style`, `image`, `font`, ...), at most 16, each a token; omitted, the empty list, which matches every destination.
- `id`: up to 1024 characters of text **(RFC, unverified)**, no control character, a `"` or `\` escaped by the serializer.
- `type` is not an option: it is `raw` for every dictionary and is not written (the RFC's default), which keeps the one kind
  Surl serves unambiguous. Any other key, a repeated key or an empty value is exit 2.

A path that is not in the content store at start is **not refused**: a test may `put_file` it later. Until the file exists
the path answers `404` as any missing file does and no dictionary is served. The option takes effect on `http`, `https` and
HTTP/3 listeners; elsewhere it has no effect. Off unless given: with no option and no seed every answer is as before.

### 3. Marking a dictionary and finding it (BL-2669)

- **Marking.** A `GET` or `HEAD` answered `200` for a dictionary's path carries
  `Use-As-Dictionary: match="<pattern>"[, match-dest=("<dest>" ...)][, id="<id>"]` serialized as an RFC 8941 Dictionary
  (the keys in that order, strings quoted, the inner list in parentheses). The body is the file as stored, never compressed
  against a dictionary (a dictionary is never its own `dcb` or `dcz`). A `206` or `304` does not carry the field.
  `Cache-Control` is not added: the dictionary's freshness is the answer's own, and a test that needs the client to store it
  adds `--add-header "<path>=Cache-Control: max-age=3600"`.
- **The hash.** The SHA-256 of the file's bytes **as the store holds them at the moment of the request**. It is not kept
  across a change: a `put_file` of the dictionary's path changes the hash at once (a cache by path may be kept only if every
  store change invalidates it). A test therefore makes "the dictionary changed on the server" by replacing the file.
- **Finding it.** For a request that can be compressed (decision 4), the one `Available-Dictionary` field is read as an RFC
  8941 Byte Sequence of 32 bytes **(RFC, unverified: a single field, a single hash)**. It names a dictionary when the hash
  equals the current hash of a configured dictionary's file **and** the request path (without its query) fits that
  dictionary's `match` **and** either the request has no `Sec-Fetch-Dest` or the dictionary's `match-dest` is empty or holds
  it. A second `Available-Dictionary` field, a value that is not a 32-byte Byte Sequence, or no field: ignored, never refused,
  and the answer is as it would be without it (the RFC's clients may send what they like; a stand-in must not turn a
  malformed field into an error).
- **`Dictionary-ID`.** Read and recorded in the `Used` and `Missed` events, **not checked**: it is the client's echo of an
  opaque `id`, and answering differently on it would hide a client defect behind a stand-in fault.
- **Hash mismatch: serve identity.** A well-formed hash that names no current dictionary, a dictionary whose `match` or
  `match-dest` the request does not fit, or a dictionary file that no longer exists: the answer is the one the request would
  get without the field (including `gzip`, `br` or `zstd` when `--compress` and `Accept-Encoding` ask), status `200`, no
  error, and a `Missed` event gives the reason (`hash-mismatch`, `not-matching`, `dictionary-missing`).

### 4. The codings `dcz` and `dcb` and how far the dictionary is used (BL-2670)

A dictionary answer is made when a dictionary was found (decision 3), the request is a `GET` or `HEAD` that would be answered
`200` with the whole of a content-store file (so no `Range` and no `206`, no route, no event stream, no listing, no error and
no dictionary file), the file is at most 4 MiB, the dictionary at most 1 MiB, and `Accept-Encoding` offers `dcz` or `dcb` with
a quality above zero. Otherwise the answer is identity or what `--compress` would make, `Missed` with the reason `too-large`
or `coding-not-offered` where it applies.

**Which coding.** The highest quality wins; on a tie `dcz` is chosen, because it uses the dictionary (below). A `dcb`-only offer
gets `dcb`. A dictionary answer takes precedence over `--compress`'s `gzip`, `br` and `zstd` for the same request, and
the answer has `Content-Encoding: dcz` or `dcb`, no `Content-Type` change, a `Content-Length` of the encoded body (HTTP/1.1,
HTTP/2 and HTTP/3 send the same bytes; `HEAD` has the headers and no body), and its `ETag`, if the content store gives one,
with the coding added the way `--compress` does it.

**`dcz` (RFC, unverified):** the 8 bytes `5E 2A 4D 18 20 00 00 00` (a Zstandard skippable frame of 32 bytes), the 32-byte
SHA-256 of the dictionary, then one Zstandard frame (RFC 8878) whose history is the **dictionary as a raw prefix**: matches may
reach back into it, there is no `Dictionary_ID`, and the window is at least the dictionary and the file together, at most 8 MiB.
**The dictionary is really used**, because that is what a test of "the body is smaller with the dictionary" asserts on and
because the hand-built encoder can do it; it takes two additions to `ZstdFrameEncoder` and `ZstdFrameDecoder` (a prefix
parameter, BL-2835), the second so the unit tests decode what was written. The frame is the encoder's own, so the same bytes
come out every run.

**`dcb` (RFC, unverified):** the 4 bytes `FF 44 43 42`, the 32-byte SHA-256, then a Shared Brotli stream (RFC 9841) with a
window of at most 16 MiB. The BCL has no Brotli dictionary (Context), so **in this ADR's first build `dcb` writes a valid
Brotli stream that does not reference the dictionary** (`BrotliEncoder`, quality 4, window 22 bits, which is what RFC 9842
allows: a decoder given the dictionary reads a stream that never asks for it, and only the header's hash must match; a plain
Brotli stream being a valid Shared Brotli stream is **unverified** and BL-2670 checks it against RFC 9841 section 2). The
`dcb` body is therefore **not smaller** than a plain `br` one, and `--aihelp` and the answer's own tests say so. The complete
answer is two filed tasks: a hand-built encoder that references the dictionary (BL-2833) and a hand-built decoder, over
`Surl.Compression`, that reads one so the tests can decode it (BL-2832), after which `dcb` switches to the encoder with no
change to the option or the header. Nothing is left out; the plain stream is the first valid step.

### 5. `Vary` and caches

Every `200` and `304` answer, and every `HEAD`, for a path that fits **any** configured dictionary's `match` carries
`Vary` with `Accept-Encoding` and `Available-Dictionary` added: the exact value `Accept-Encoding, Available-Dictionary` when
the answer has no `Vary`, and merged (case-insensitive, no duplicates, existing tokens first) when it has one, a `Vary: *`
left alone. This is so for the identity answer too, because a cache that stored an identity answer without the field would
serve it to a client that sent a hash (RFC 9842 section 6.2, **RFC, unverified**). The dictionary file's own answer carries
the same `Vary` when its path fits a rule's `match`.

### 6. Cross-origin requests

RFC 9842 section 9.3 makes dictionary compression unsafe across origins unless the CORS check passes **(RFC, unverified)**.
The server follows its section 9.3.3 as a rule of the answer: when the request carries `Sec-Fetch-Mode: cors` and an `Origin`,
a dictionary answer is made only if the response (with the fields `--add-header` adds) has an `Access-Control-Allow-Origin` of
`*` or equal to the `Origin`; otherwise the answer is identity and `Missed` says `cors`. A request with no `Sec-Fetch-Mode`
(upstream curl, any non-browser test) is not subject to it. The RFC's secure-context rule (section 8) binds the client; `surl`
answers the same over `http` and `https`, so a loopback test needs no certificate.

### 7. The stand-in answers

1. **Embeddable and composable.** Rules are the option, `SurlServerOptions.CompressionDictionaries` and the store of decision
   8; nothing is static, so many instances side by side hold different dictionaries. Dictionaries are **files of the shared
   content store**: a test seeds one through `--directory`, `Files` or `put_file`, and the same bytes are readable by FTP or
   SFTP; replacing it with `put_file` changes its hash (decision 3). A dictionary of one instance never serves another.
2. **Observable.** The exchange (published by the HTTP server) shows, in `get_exchanges`, `Use-As-Dictionary` on the
   dictionary's answer and `Content-Encoding`, `Vary` and the encoded bytes on a dictionary answer. The store of decision 8 adds
   `StoreChangedEvent`s with the changes `Used` (a dictionary answer was made, `Name` the page's path, `ByteCount` the encoded
   bytes) and `Missed` (`Name` the page's path, the reason as above) and the dictionary rules it holds; the exchange itself
   needs no new event type.
3. **Controllable.** Rules can be added and removed while the instance runs (decision 8); seeded with the files, reset and
   snapshot/restore carry them as decision 8 says.
4. **Fault-injectable.** An answer is an ordinary HTTP exchange: `delay`, `drop` (also `after-bytes`, which cuts an encoded
   body mid-stream), `error;reply=<status>` and `refuse-login`, scoped to the page's or the dictionary's path, act as for every
   answer (the first three before or while the encoded body is written; `error` and `refuse-login` before it, so no
   dictionary is served). `out-of-space` does not apply. **No new fault kind**; a test that wants "the dictionary changed
   since the client stored it" replaces the file; one that wants "the server does not support the coding" gives no rule.
5. **Deterministic.** No clock and no random number: the hash, the two stream writers and the order of the `Vary` tokens are
   functions of the bytes and the request, so a test gets the same body every run. `--random-seed` has no effect.

### 8. The `compression-dictionaries` store and `--seed` (BL-2834)

A new in-memory `compression-dictionaries` store (ADR-0200), held by an instance that serves an `http`, `https` or HTTP/3
listen URL, present and empty until a rule is added. Operations (served by every host's generic `list_store_operations` and
`run_store_operation`, the control endpoint's store routes and `--seed`): `add_dictionary` (seed: `path`, `match`,
`match_dest`, `id`, `keep_on_reset`; the grammar and refusals of decision 2, a path already present or a 17th rule being the
store's own refusal), `remove_dictionary` (`path`), `list_dictionaries` (list: `path`, `match`, `match_dest`, `id`,
`sha256_hex` and `size` of the file now, `null` when it is missing) and `read_uses` (read: each dictionary answer and each
`Missed`, newest 1,000: `path`, `dictionary_path`, `coding`, `reason`, `dictionary_id` as received, `original_bytes`,
`encoded_bytes`). Rules from the option are rules of the store from the first answer. Reads publish nothing and consult no
fault (ADR-0164). **Reset** removes the rules added by `add_dictionary` without `keep_on_reset` and empties `read_uses`; the
option's rules are configuration and stay. **Snapshot and restore** take and put back every rule (not the files, which are the
content store's own to snapshot).

### 9. The three hosts and `--aihelp`

- **`Surl.Api`.** `SurlServerOptions.CompressionDictionaries`, an `IList<SurlCompressionDictionary>` (`Path`, `Match`,
  `MatchDestinations`, `Id`), added never repurposed, composed as repeated `--compression-dictionary` options by
  `SurlServerArguments` (the item grammar of decision 2 is built from the members, so a `;` or `=` in a value is
  percent-encoded there), a refusal being a `SurlServerStartException` with the option's text. The dictionary and the pages
  are `SurlServerOptions.Files` (or `--directory`) as for any file.
- **`surl-mcp`.** `start_server`'s existing `arguments` array takes `--compression-dictionary` with no schema change, as the
  DPoP and Privacy Pass options do (ADR-0223); the store's operations are the generic `run_store_operation` ones. `get_exchanges`
  shows `Use-As-Dictionary` and the codings. **`start_server` gains no new field**, so `Surl.Mcp.UnitLibrary` is not changed.
- **`--aihelp`.** The `http` topic gains the option, its grammar, the two codings, the `Vary` value, the identity fallback, and
  that `dcb` does not yet use the dictionary (until BL-2833); its example shows upstream curl's generic form:
  `curl -D - -o page.dcz -H "Available-Dictionary: :<base64 sha-256>:" -H "Accept-Encoding: dcz" http://127.0.0.1:8080/page.html`.
  Behaviour an `AiHelpProse` paragraph or `AiHelpExamples` entry describes changes with it in the same diff.

### 10. Limits (ADR-0006)

At most 16 rules, a dictionary of at most 1 MiB, a compressed file of at most 4 MiB (so the Zstandard window stays under the
8 MiB every `dcz` decoder must take, and the Brotli window under 16 MiB), a `match` of at most 1,024 characters, an `id` of at
most 1,024, a `match-dest` list of at most 16. A request past a limit is answered identity, never an error.

### 11. Build and the tasks this ADR changes or files

BL-2669 to BL-2674 are the build; their criteria are amended as their `## Log` lines and bodies say (the `match` subset, `match-dest`,
`Dictionary-ID`, the section 9.3.3 rule, the `Vary` merge and the limits to BL-2669 and BL-2670; the grammar to BL-2671; the
`arguments` reach, with no `start_server` field, to BL-2672). Four tasks are filed:

- **BL-2835** the Zstandard encoder and decoder take a raw prefix dictionary (BL-2670's `dcz` waits for it);
- **BL-2832** a hand-built Brotli decoder that reads a compound dictionary, so tests can decode `dcb` bodies that reference it;
- **BL-2833** a hand-built Brotli encoder that references a compound dictionary, after which `dcb` uses the dictionary;
- **BL-2834** the `compression-dictionaries` store (decision 8).

## Consequences

- A test marks a file, replaces it, fetches a page with the hash and gets the same bytes every run; sending a stale hash after
  `put_file` shows exactly the identity answer a real server gives.
- `dcz` bodies are smaller than the same page without the dictionary whenever the page shares text with it; `dcb` bodies are
  valid and decode, but equal a plain Brotli body until BL-2833 lands, which the help says.
- A `Vary` is added to every answer under a `match`, so a test that asserts "no `Vary`" on such a path must use another path.
- Not built here, to be filed when asked for: `type` values other than `raw`, a client that stores a dictionary
  (`Surl` never fetches), the client side of the Curl port's dictionary use, a `Dictionary-ID` check, a dictionary of the
  dictionary's own compression.
- The configuration only grows: the option, `CompressionDictionaries`, the store and the two codings are additions.

## Alternatives considered

- **Write both codings as streams that ignore the dictionary** (the task's smaller option). Simplest, but a test that asserts
  the body shrinks with the dictionary would pass on nothing, and the hand-built Zstandard encoder can do the real thing.
  Refused for `dcz`; accepted for `dcb` as a first step, because the BCL cannot.
- **Use `System.IO.Compression` Zstandard.** Not in .NET 10, and the solution's rule is to hand-build.
- **Compress against the dictionary when `Available-Dictionary` is present, whatever `match` says.** Lenient to the point of
  hiding a client that sends the hash for the wrong URL. Refused; the match is part of the contract.
- **Refuse a malformed `Available-Dictionary` with `400`.** A real server ignores what it cannot use. Refused.
- **A dictionary by hash only, with no path** (a store of blobs). Loses the "one content store, many protocols" property: a test
  could not read the dictionary over FTP or replace it by `put_file`. Refused.
- **Default `match` to the dictionary's own directory.** A test that puts the dictionary in `/dict/` and the pages in `/` would
  see nothing compressed with no reason shown. Refused; the default is `/*` and the answer's field shows it.
- **Add `Vary` only to compressed answers.** Breaks caches, which RFC 9842 section 6.2 warns of. Refused.

## Amendment 1 (BL-2669, 2026-12-11): RFC 9842 read in full

Decided by Claude under Stewart's delegation. BL-2669 downloaded `https://www.rfc-editor.org/rfc/rfc9842.txt` to disk (35,626 bytes,
878 lines) and read sections 2 to 9 as the file holds them, not through a summary. What it settled:

**Confirmed as the ADR wrote them.**
- Section 2.1: `Use-As-Dictionary` is a Structured Field Dictionary with `match`, `match-dest`, `id` and `type`. `match` is a String, required,
  "does not support using regular expressions", and operates on the percent-encoded path. `match-dest` is an Inner List of Strings, empty by
  default, and an empty list "MUST match all destinations". `id` is a String of up to 1024 characters, empty by default. `type` is a Token,
  `raw` by default (the example in section 2.1.5.1 is `match="/product/*", match-dest=("document")`).
- Section 2.2: `Available-Dictionary` is a Byte Sequence holding the SHA-256 "of a single available dictionary"; "the client MUST only send a
  single `Available-Dictionary` request header with a single hash value".
- Section 2.3: `Dictionary-ID` is a String of up to 1024 characters that echoes the stored `id`; section 2.1.3 says the server "MUST NOT" rely
  on the id to guarantee the contents and "the dictionary hash MUST be validated before use", which is why Surl reads the id and never checks it.
- Section 4: `dcb` header is 36 bytes, `0xff 0x44 0x43 0x42` then the 32-byte SHA-256; window at most 16 MB; the dictionary is a `raw` dictionary
  used as a prefix dictionary (RFC 9841 section 8.2). Section 5: `dcz` header is 40 bytes, `0x5e 0x2a 0x4d 0x18 0x20 0x00 0x00 0x00` then the 32-byte
  SHA-256; a Zstandard skippable frame; the dictionary is a raw dictionary as Zstandard section 5 says.

**Corrected.**
1. **Decision 6 (cross-origin) was wrong about the rule.** Section 9.3.3 is an algorithm that returns FALSE for a cross-origin request that
   fails CORS: (1) no `Sec-Fetch-Site` gives TRUE; (2) `same-origin` gives TRUE; (3) no `Sec-Fetch-Mode` gives TRUE; (4) `navigate` or `same-origin`
   gives TRUE; (5) `cors`: FALSE with no `Access-Control-Allow-Origin` in the response, FALSE with no `Origin` in the request, TRUE when the response
   field is `*`, TRUE when it equals the `Origin`; (6) otherwise FALSE (so `no-cors` and `websocket` are FALSE). The ADR tested only
   `Sec-Fetch-Mode: cors` with an `Origin`. Surl implements the whole algorithm (`CompressionDictionaryRules.AllowsDictionaryCompression`), and a
   FALSE answer means no dictionary answer and `Missed` with the reason `cors`. A request with no `Sec-Fetch-Site` is not subject to it even when it
   sends `Sec-Fetch-Mode: cors`; a test of the cors case therefore sends `Sec-Fetch-Site: cross-site` (or `same-site`). The RFC says FALSE means
   "precautions such as not using dictionary-based compression should be considered", so refusing is Surl's choice, as decision 6 already said.
2. **The `dcz` window (decision 4).** Section 5 says a `dcz` client MUST decode a window of at least 8 MB or 1.25 times the dictionary, whichever
   is greater, up to 128 MB. The ADR's "at most 8 MiB" is Surl's own bound, not the RFC's; it stays (4 MiB file plus 1 MiB dictionary is below it)
   and is a limit of Surl, not of the RFC.
3. **Decision 5 (`Vary`) is wider than the RFC.** Section 6.2 says only "If the response is cacheable, it MUST include a `Vary` header" for a
   response compressed with a dictionary, with the example `Vary: accept-encoding, available-dictionary`. It says nothing of identity answers or of
   `304` or `HEAD`. Adding `Vary` to every answer under a `match` is Surl's decision (a cache that stored an identity answer without it would serve
   it to a client that sent a hash), made here for that reason alone; the alternative "Add `Vary` only to compressed answers" is not "which RFC
   9842 section 6.2 warns of": section 6.2 requires it for the compressed answer only. BL-2670 builds `Vary` as decision 5 says.
4. **"Ignored, never refused" (decision 3) is Surl's rule, not the RFC's.** The RFC has no sentence on a malformed `Available-Dictionary`; the
   nearest text is section 9.1, where a server "would just ignore any `Available-Dictionary` requests that do not use the updated hash". The task
   BL-2669 said "as the RFC says"; it is corrected to "as section 9.1 implies and a stand-in should".
5. **Section 8** says dictionary transport "MUST only be used in secure contexts (HTTPS)". It binds the client; decision 6's last sentence stands.

**Added by this task (decisions the ADR left open).**
- **Matching.** `match` is tested against the request path without its query. The RFC delegates to the URL Pattern standard (not read here); for
  a pattern given as a constructor string with no search part the standard leaves the search component a wildcard, which is what path-only
  matching does. A relative `match` (not starting with `/`) is resolved against the dictionary's directory, as a URL Pattern with a base URL is.
  Refused with `match: ...`: an empty pattern, one over 1,024 characters, `(` `)` `{` `}` `+` `?` `#` `\`, a space, control or non-ASCII
  character, and a `:` not followed by a name (letters, digits, `_`, `$`, not starting with a digit).
- **`match-dest` and `id` values.** Each destination is a token of ASCII letters, digits, `-` and `_`; an `id` is printable ASCII (so it serializes
  as an RFC 8941 String with no further encoding). Both are refusals of `CompressionDictionaryRule.TryCreate`, which BL-2671's option uses.
- **Why a lookup missed.** A well-formed hash that is the hash of some configured dictionary's file but of none that fits the request: `not-matching`.
  Otherwise, if a rule that fits the request has a file that is gone: `dictionary-missing`; else if one is over 1 MiB: `too-large`; else
  `hash-mismatch`. A cross-origin request that fails section 9.3.3: `cors`. The reason and the `Dictionary-ID` read are on
  `CompressionDictionaryLookup`, ready for BL-2670's `Missed` event; the lookup carries the dictionary's bytes and hash so BL-2670 reads the
  file once.
- **Two servers, same mark.** `CompressionDictionaryHandler` adds `Use-As-Dictionary` to the `200` of a `GET` or `HEAD` of a dictionary's path
  for HTTP/1.x, HTTP/2 and HTTP/3 (`HttpProtocolServer.CompressionDictionaries`, `Http3ProtocolServer.CompressionDictionaries`), inside `--add-header`'s
  fields so those follow it. `Vary` is BL-2670's.

## Amendment 2 (BL-2670, 2026-12-11): RFC 9841 read; the codings built

Decided by Claude under Stewart's delegation. BL-2670 downloaded `https://www.rfc-editor.org/rfc/rfc9841.txt` (1,214 lines) and read sections 2, 3 and 7 as the file holds them.

**Settled.**
- Section 7: "The format of a shared brotli compressed data stream without a framing format is backwards compatible with brotli [RFC7932] with the following optional differences": LZ77 dictionaries, custom static dictionaries, large-window. Section 3: "If no shared dictionary is set, the decoder behaves the same as in [RFC7932] on a brotli stream." So **a plain Brotli stream is a valid `dcb` body** (RFC 9842 section 4: the 36-byte header, then a Shared Brotli stream). The point decision 4 left unverified is verified.
- Section 3.2 redefines the static-dictionary word id when a dictionary is set: `word_id = distance - (max allowed distance + 1 + LZ77_DICTIONARY_LENGTH)`. A plain stream that **refers to Brotli's built-in static dictionary** would decode to other bytes for a client that holds the dictionary. So the BCL `BrotliEncoder` is called at **quality 1** (window 22 bits), its one-pass fast path, which does not search the static dictionary. That is read from the encoder's design, not from the RFC; the tests decode every `dcb` body with `BrotliCompoundDictionaryDecoder` given the dictionary (and without it) and compare to the file, which fails if a static word appears in the tested page. It is no proof for every input; BL-2833's own encoder removes the question.

**Decided here (the ADR left them open, or had them wrong).**
1. `Surl.Protocol.Http.UnitLibrary` did **not** reference `Surl.Compression.UnitLibrary` as the ADR's header said; BL-2670 adds the project reference (a horizontal library of ADR-0002 decision 3's table, per ADR-0105 decision 4).
2. The server has no `--compress`, so there is no `gzip`, `br` or `zstd` answer for a dictionary answer to take precedence over; decision 4's sentences about `--compress` apply when such an option exists.
3. **`HEAD` gets `Vary` and no coding.** A `HEAD` answer has no body and no mapping the handler may read for the caller (the login and share rules are the answerer's), so it cannot compute the encoded `Content-Length`. A `HEAD` that sends `Available-Dictionary` sees the identity head.
4. **`ETag`**: the encoded body is another representation (RFC 9110 section 8.8.3), so a quoted tag gets `-dcz` or `-dcb` before its closing quote (`"abc"` becomes `"abc-dcz"`). A request's `If-None-Match` is judged by the answerer against the stored file's tag, so a client revalidating with the coded tag gets `200`, not `304`.
5. **`Accept-Encoding`**: every field and comma element is read; a coding is offered by name (`*` offers neither) with a quality above zero (a malformed quality, or one outside 0 to 1, withdraws the offer); the higher quality wins and `dcz` a tie.
6. **When**: a `GET` answered `200` whose body is the whole of one content-store file of at most 4 MiB, with no `Content-Encoding` already, whose path is no dictionary's, and for which `CompressionDictionaryRules.FindAsync` finds a dictionary. A `Range` answer, a route (`HttpAnswerBody.Bytes`), a stream, an error and a larger file are served as before.
7. **`Vary`** is added as decision 5 says to every `200` and `304` of a `GET` or `HEAD` whose path fits any dictionary's `match`: tokens are compared case-insensitively over every `Vary` field, missing ones are appended to the first `Vary` field, a `*` leaves it alone, and with no `Vary` field `Accept-Encoding, Available-Dictionary` is added.
8. No `Used` or `Missed` event is published: the `compression-dictionaries` store of decision 8 (BL-2834) does not exist yet.

## Amendment 3 (BL-2834, 2026-12-12): the store built; its name, events and reasons

Decided by Claude under Stewart's delegation. Amends decisions 7 and 8 and Amendment 2 item 8; the rest stands.

1. **The name is `compression_dictionaries`.** A `StoreName` is snake_case (`StoreName`; BL-2810 met the same with `privacy_pass`), so decision 8's `compression-dictionaries` cannot be a store name. Operations, arguments and change names are as decision 8 says (`add_dictionary`, `remove_dictionary`, `list_dictionaries`, `read_uses`; `match_dest` in place of the option's `match-dest`, a comma list, and a refusal that names the argument says `match_dest`).
2. **Where it lives.** `CompressionDictionaryStoreRegistration` in `Surl.Composition.Stores` over `CompressionDictionaryRules`, which is now the one mutable book the HTTP servers read: rules given to its constructor are configuration (kept by a reset), `Add(rule, keepOnReset)` adds one, `Remove`, `Reset`, `TakeSnapshot`, `ListAsync` and the recorded `Uses` (newest 1,000) are the store's. Registering it in `ComposeStores` waits on BL-2671 (the rules' creation) and is BL-2893.
3. **Change names** are `seeded`, `removed`, `used`, `missed`, `reset` and `restored`. `StoreChangedEvent` has no reason member, so `missed` carries the reason in `Name`: the page's path, one space, the reason (`hash-mismatch`, `not-matching`, `dictionary-missing`, `too-large` or `cors`; a path holds no space, so it parts unambiguously). `used` has `Name` the page's path and `ByteCount` the encoded bytes. `read_uses` has the rest (`dictionary_path`, `coding`, `dictionary_id`, `original_bytes`, `encoded_bytes`). No event holds a byte of a dictionary or a page. A request that names no dictionary, or offers neither coding, records nothing.
4. **`list_dictionaries`** writes `path`, `match`, `match_dest` (comma list), `id`, `sha256_hex` (no value when the file is missing or past 1 MiB, never the stale hash), `size` (left out when the file is missing) and `keep_on_reset`. A `put_file` of the dictionary changes `sha256_hex` at once.
5. **Reset** removes rules added without `keep_on_reset` and empties `read_uses`; **restore** puts every rule back, with its `keep_on_reset`, and empties `read_uses`.

## Amendment 4 (BL-2862, 2026-12-12): a HEAD gets the GET's head

Decided by Claude under Stewart's delegation. Replaces Amendment 2 decision 3; the rest stands.

1. **A `HEAD` that would have been coded gets the coded head.** RFC 9110 section 9.3.2 says a `HEAD` answer carries the fields a `GET` would, so a `HEAD` with the same `Accept-Encoding` and `Available-Dictionary` as a `dcz` or `dcb` `GET` gets that `GET`'s `Content-Encoding`, encoded `Content-Length`, coded `ETag` and `Vary`, and no body, over HTTP/1.1, HTTP/2 and HTTP/3.
2. **How, without asking the login or the share rules again.** The answerer already mapped the file for the caller. For a `HEAD` of a whole file it now sets `HttpAnswer.HeadSource`, the `ContentFile` a `GET` would send; writers ignore it. `CompressionDictionaryHandler` encodes that file as it does a `GET`'s (at most 4 MiB, so a `HEAD` reads the file) and clears `HeadSource`. A `HEAD` that is not a whole file, or an answer that sets none, is as before: `Vary` only.
3. A coded `HEAD` is recorded as a use, as a `GET` is.
