---
id: BL-2421
title: Cite the Xmpp tests that prove three rows and add the SCRAM channel-binding gs2 refusal test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests, Documentation/Conformance/Extended/Xmpp.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2421 — Cite the Xmpp tests that prove three rows and add the SCRAM channel-binding gs2 refusal test

## Goal

Four Xmpp matrix rows cite the tests that prove them.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first.

1. **RFC6120-6.4.1-1** (ANONYMOUS listed only under `--allow-anonymous`): cite the test asserting `MechanismFeatures("SCRAM-SHA-256", "SCRAM-SHA-1", "PLAIN", "ANONYMOUS")` at `XmppAnonymousLoginTests.cs:24`.
2. **Surl-Tls-2**: cite `ServerTlsCompositionTests.FindListenUrlWithoutCertificate_XmppWithNoCertificateAndNoLoosening_IsTheXmppListenUrl` and `...XmppWithALooseningOrACertificate_IsNull` (`ServerTlsCompositionTests.cs:69-83`). No test asserts exit code 58 for plain `xmpp`; say so in the row rather than adding a test outside this project.
3. **RFC6120-11.1-1**: cite `XmppServerTests.ServeAsync_ElementBeforeAuthentication_EndsTheStreamWithItsError` for the entity-reference case (`XmppServerTests.cs:168`).
4. **RFC5802-5-1** "gs2 header `p` is refused": no test sends `p=`. Add `XmppSaslLoginTests.StartAsync_ScramWithAChannelBindingGs2Header_IsRefused` (`Auth("SCRAM-SHA-1", Base64("p=tls-unique,,n=user,r=abc"))`, assert the `<failure>` the server gives).

## Acceptance criteria

- [x] RFC6120-6.4.1-1, Surl-Tls-2 and RFC6120-11.1-1 cite the tests named above.
- [x] The gs2 test exists, passes and is cited in RFC5802-5-1.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Four Xmpp rows cite their tests; gs2 channel-binding refusal test added
