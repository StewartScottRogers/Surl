---
id: BL-2804
title: Fix PR 209's CI failures: Windows CA-store removal denied and macOS non-listening port
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-2608, BL-2607]
touches: [Foundation/Surl.Networking.UnitLibrary/UserIntermediateStores.cs, Foundation/Surl.Networking.UnitLibrary/IntermediateStoreLeases.cs, Foundation/Surl.Networking.UnitTests/ServerTlsSettingsTests.cs, Application/Surl.Composition.UnitTests/TlsClientLdapDirectoryConnectorTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2804 — Fix PR 209's CI failures: Windows CA-store removal denied and macOS non-listening port

## Goal

Stopping a TLS server never throws when the Windows CurrentUser CA store refuses to remove an intermediate. The LDAP "nothing listening" test passes on macOS. With both fixed, the CI workflow is green on Windows, Linux and macOS for `factory/phase-1`, so merge PR 209 (or its successor) can proceed.

## Context

CI for the frozen merge PR #209 (`factory/merge-20261211-1237`, run 48860200270) failed on two tests.

1. **Windows (windows-latest and win-arm64), `Surl.Networking.UnitTests`.**
   - `ServerTlsSettingsTests.CreateAuthenticationOptions_Intermediates_AreInTheCertificateContext` and `ServerTlsSettingsTests.Dispose_AChainWithAFreshIntermediate_LeavesNothingInTheUserCaStore` throw `System.Security.Cryptography.CryptographicException: Access is denied.`
   - The exception comes from `StorePal.Remove`, called from `UserIntermediateStores.CurrentUserIntermediateStore.Remove` (line 45), `IntermediateStoreLeases.Release` (line 71) and `ServerTlsSettings.Dispose` (line 183).
   - BL-2608 (Surly item 20) added this cleanup. On a hosted runner, `X509Store.Remove` on `CurrentUser\CA` is denied, though `Add` succeeded.
   - This is a product bug as well as a test failure: `Dispose` must not throw, or `surl` would fail when it stops. Cleanup is best effort. A refused removal is caught, warned about once (in whatever form `ServerTlsSettings` warns today), and the lease is still released. ADR-0002 rules and secure-by-default still apply. Do not stop adding intermediates; that is the item-20 crash fix.
   - The tests must also hold on a machine whose store refuses removal. Inject the store seam (`UserIntermediateStores` already has one) so a fake store can refuse removal. Keep the real-store test conditional, or make it tolerate a refused removal without asserting it removed.
2. **macOS (macos-latest and osx-x64), `Surl.Composition.UnitTests`.**
   - `TlsClientLdapDirectoryConnectorTests.ConnectAsync_NothingListening_ReachesTheCallerAsARefusedTlsClientException` fails `Assert.AreEqual(TlsClientFailure.Refused, exception.Failure)` after about 7 s.
   - BL-2607 (2df2cd16a) changed it to connect to a port bound without `Listen`. Linux and Windows answer that with a refusal (RST); macOS evidently does not, and the connect times out.
   - Find a port arrangement that is refused on all three platforms and is not racy, as BL-2607 required (the original flake was a freed port being reused).
   - If no such arrangement exists, pin each platform's answer in its own test, as CLAUDE.md's platform rule says. Never assert a Windows-only or Linux-only behaviour without an `OSCondition`.

## Acceptance criteria

- [x] `ServerTlsSettings.Dispose` (and `IntermediateStoreLeases.Release`) never throws when the store refuses removal. A unit test with a fake store that throws `CryptographicException` on `Remove` proves it, and shows the lease count still drops.
- [x] Neither `ServerTlsSettingsTests` test depends on the real `CurrentUser\CA` store permitting removal.
- [x] The LDAP "nothing listening" test asserts a refusal on every platform where one occurs, without a race. Any platform that answers differently is pinned in its own `OSCondition` test.
- [x] `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage, with complexity of at most 10.
- [x] A CI run of the `CI` workflow on `factory/phase-1`, dispatched once with `dispatch-workflow.ps1`, is green on Windows, Linux and macOS for these tests. Record its run id in the Log.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Blocked. Waiting for run:48873532910
- 2026-12-11: Blocked -> Doing. CI run 48873532910 finished green
- 2026-12-11: Doing -> Done. CI run 48873532910 green on Windows, Linux and macOS at 62af05934; merged to master in PR 210 (19a126451)
