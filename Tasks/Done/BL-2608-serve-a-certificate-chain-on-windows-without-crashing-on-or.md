---
id: BL-2608
title: Serve a certificate chain on Windows without crashing on, or filling, the user's CA store
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary/ServerTlsSettings.cs, Foundation/Surl.Networking.UnitTests/ServerTlsSettingsTests.cs, Application/Surl.Composition.UnitLibrary/ServerTlsComposition.cs, Application/Surl.Composition.UnitTests/ServerTlsCompositionTests.cs, Documentation/Planning/Decisions/ADR-0208-a-served-certificate-chain-leaves-no-intermediate-in-the-user-store.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2608 — Serve a certificate chain on Windows without crashing on, or filling, the user's CA store

## Goal

`surl --cert chain.pem --key leaf.key https://...` never ends with an unhandled exception when the chain cannot be built: it exits 58 naming the certificate file, and starting it does not leave the served intermediate in `Cert:\CurrentUser\CA`.

## Context

This is a bug, and it stands alone. Source: the Surly book's request list, `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 20. Read the repro there. Do not copy the report into this repository, and do not edit it.

What happens: on Windows, every start of HTTPS with a chain file adds the intermediate to `Cert:\CurrentUser\CA`. Once dozens of intermediates with the same name pile up there (37 named `CN=Test Intermediate` on the book's machine), `SslStreamCertificateContext.Create(servingCertificate, intermediates, offline: true)` throws `CryptographicException: An unknown chain building error occurred`. The call is in the `ServerTlsSettings` constructor (`Foundation/Surl.Networking.UnitLibrary/ServerTlsSettings.cs`). Nothing catches it, so the process ends with 0xE0434352.

Where to start:
- `ServerTlsComposition.CreateSettings` builds the settings. `ServerTlsComposition.DescribeTlsFileFailure` already turns a `TlsFileLoadException` into `(58) Could not load the server certificate: ...`. Answer this failure the same way, and name the `--cert` file.
- Recipes broken by it: `https-serve-a-certificate-chain` and `certificate-transparency-require-a-logged-certificate`.
- ADR-0010 is the server-side TLS contract, and section 6 explains the PKCS#12 re-import.
- Oracle: this is a start-up failure of Surl itself, so it involves no curl exchange. The exit code follows the existing rule for a certificate Surl cannot load: `SurlExitCode.CertificateProblem` (58).

Stand-in: a test suite that starts many HTTPS instances in a row through `Surl.Api` hits this sooner than a person does. The fix must hold for many starts in one process and for instances running side by side.

## Acceptance criteria

- [x] When building the TLS certificate context throws `CryptographicException`, `surl` exits `SurlExitCode.CertificateProblem` (58) with one line naming the `--cert` file, for example `(58) Could not load the server certificate: <file>: <reason>`. A test in `ServerTlsCompositionTests.cs` proves it through an injected context factory that throws, so no real store is needed.
- [x] `ADR-0208-a-served-certificate-chain-leaves-no-intermediate-in-the-user-store.md` records, with the evidence read from the .NET 10 source or documentation, how `SslStreamCertificateContext.Create` comes to write to `Cert:\CurrentUser\CA`. It also records which of two remedies Surl takes, and why: never leave a served intermediate in the user's store, or build the context so that a crowded store cannot stop it. The ADR is listed in `Documentation/Planning/Decisions/README.md` and marked "Decided by Claude under Stewart's delegation".
- [x] The remedy the ADR chose is built in `ServerTlsSettings`. A test marked `[OSCondition(OperatingSystems.Windows)]` in `ServerTlsSettingsTests.cs` builds settings for a chain whose intermediate has a fresh random name, disposes them, and finds no certificate with that intermediate's thumbprint left in `Cert:\CurrentUser\CA`. The test removes any such certificate in its cleanup, either way.
- [x] Every other new test is platform-neutral and passes on Windows, Linux and macOS. No Windows path, store or error text appears outside the `[OSCondition(OperatingSystems.Windows)]` test.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Networking.UnitLibrary` and `Surl.Composition.UnitLibrary` stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. A served chain leaves no intermediate in the user's CA store (shared lease count), and a chain that cannot be built exits 58 naming the --cert file (ADR-0208)
