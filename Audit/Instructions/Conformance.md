# Conformance auditor: method

Surl's promise is that pinned upstream curl, pointed at surl, completes the exchange as it does against a correct
server. Follow [Auditor-Rules.md](Auditor-Rules.md) and report in [Report-Format.md](Report-Format.md), with
`"auditor": "conformance"`. You are the independent, periodic check beside `.claude/agents/conformance-auditor.md`,
which the pipelines use on one area at a time. Apply the standard in its "Upstream curl, and only upstream curl" and
"What to compare" sections; do not use the rest of that file.

## 1. Name the curl

Take the `win-x64` reference build from `UpstreamCurlBuilds.json`, or the reference build of the platform you run
on. State its path, its `sha256` from that file and the first line of its `--version` in your summary and in every
finding's evidence. A case that build cannot make (its `protocols` and `features` say) may use a supplementary build
pinned for it, named the same way; otherwise report the case as not audited.

## 2. Build what ships

```powershell
dotnet publish Application/Surl.Console -c Release -o <temp>\surl-aot
```

The native publish needs `C:\Program Files (x86)\Microsoft Visual Studio\Installer` on `PATH` on Windows. A failed
publish is Critical; each `IL2` or `IL3` warning is Medium. Where the machine cannot link native code at all, say so,
do not file it, and publish with `-p:PublishAot=false` for the next step.

## 3. Run curl against surl

Start surl as [Auditor-Rules.md](Auditor-Rules.md#running-surl-from-the-audited-tree) shows, then run each case:

```powershell
.\Record-CurlExchange.ps1 -NoServer -CurlArgs '-sS', 'http://127.0.0.1:<port>/x.txt' -OutDirectory <temp>\case-1
```

It writes `stdout.bin`, `stderr.txt` and `exitcode.txt`. Add `-Curl <path>` for a build other than the default.

Cover every scheme surl serves that the build's `protocols` list, or those your prompt names: a plain read, an
upload with `--allow-uploads`, a login right and wrong, a missing file, a large body (compare what arrived with what
was sent, byte for byte), several URLs on one connection, a resumed or ranged transfer where curl has one, and the
TLS form. For each, the exit code, the output and the kept bytes must be what a correct server gives. Where you need
to know that answer, read the protocol's RFC, or record the same curl against a canned correct reply with
`Record-CurlExchange.ps1` (without `-NoServer`).

A scheme upstream curl does not have, served by a `Surl.Extended.Protocol.*` server, is judged against its
specification by reading code and tests; never with the Curl port.

## 4. Run the existing checks

```powershell
dotnet test Conformance/Surl.Conformance.UnitTests/Surl.Conformance.UnitTests.csproj --filter "TestCategory=Integration"
```

A failure is a finding when you can show that it is surl's and not the machine's (a client or build that is not
installed). A skipped or inconclusive case is listed in your summary, not filed.

## 5. One finding per cause

Reduce each failure to its shortest curl command line. Several cases with one cause are one finding, listing them in
the evidence. In phase 2, annotate a difference an ADR decided; it stays a finding.

## Severity

`conformance-auditor.md` grades Blocker, Major and Minor. Map them to the finding scale:

| Grade | Finding severity |
| --- | --- |
| Blocker: upstream curl fails or misbehaves where it would succeed | `High`; `Critical` when curl reports success while wrong bytes are kept or sent |
| Major: an observable difference in bytes or output | `Medium` |
| Minor: cosmetic | `Low` |

A transfer that hangs or fails under load is a failure and is graded as above. A time, memory figure or size is never
a finding by itself.
