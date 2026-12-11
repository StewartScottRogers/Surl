---
paths:
  - "**/*.UnitTests/**"
---
# Testing rules

- Framework: MSTest, the test framework in the .NET SDK. Assertions: the built-in
  `Assert`. No third-party test, mocking, or assertion library — write a hand-rolled
  fake instead (see the root `CLAUDE.md`).
- `[TestClass]` on the class, `[TestMethod]` on each test. MSTest discovers by
  attribute, so a test method without one silently never runs.
- The MSTest analyzers are on and warnings are errors: take the fix the analyzer names
  (`Assert.IsEmpty` over `Assert.AreEqual(0, ...)`, and so on) rather than suppressing
  it. MSTest 4 removed `Assert.ThrowsException<T>`; it is `Assert.ThrowsExactly<T>` and
  `Assert.ThrowsExactlyAsync<T>` now, and they demand that exact type — a
  `TaskCanceledException` escaping where the test expects `OperationCanceledException`
  is a failure, so cancel with `CancellationToken.ThrowIfCancellationRequested()`. Assembly-level settings live in `MSTestSettings.cs` at the repository root, which
  every test project links; tests run method-level parallel, so share no state between
  them.
- Test project name: the production project with `.UnitTests` in place of
  `.UnitLibrary` (e.g. `Surl.Core.UnitLibrary` -> `Surl.Core.UnitTests`), in its own
  directory beside it in the same category folder (CLAUDE.md, "Repository layout"). Never under a `tests/` folder.
- One test class per production class: `<ClassName>Tests`.
- Test method names: `MethodName_Condition_ExpectedResult`.
- A test project's own implementation of `IContentFileSystem` starts with `UnitTest`
  (`UnitTestInMemoryContentFileSystem`, `UnitTestThrowingContentFileSystem`), and so
  does its file, so no test fake can be taken for the production
  `DiskContentFileSystem` (Stewart, 2026-09-29).
- Arrange / Act / Assert sections separated by a blank line.
- A test gets `[TestCategory("Integration")]`, which the fast run excludes with
  `--filter "TestCategory!=Integration"`, when it starts a process (pinned upstream curl,
  the Curl port's client, `surl`), asks real DNS, reads or writes outside a temp directory
  of its own, or is slow (a full RFC test vector and the like). A test that uses only
  loopback sockets (TLS over loopback included) and its own temp directory, and cleans up
  after itself, is a fast test and must pass on Windows, Linux and macOS (Stewart,
  2026-12-07). A project's own `CLAUDE.md` may keep more out of the fast run, as
  `Surl.Content`'s does for the disk.
- Protocol tests must not need `Integration`: drive the protocol server through a hand-written fake
  `IConnection` replaying request bytes measured from pinned upstream curl - never bytes
  from the Curl port (ADR-0003). Needing a live client means the seam is in the wrong
  place. The one exception is the extended servers, `Surl.Extended.Protocol.*` (ADR-0083):
  their fakes replay bytes written from the protocol's specification and its examples
  (upstream curl cannot speak those schemes), and the Curl port's pinned client may run
  against them only in `Integration` tests in `Surl.Conformance.CurlPort.UnitTests`, never as the
  source of an expected value.
- No `Thread.Sleep`; use fakes for time (`TimeProvider`).
- A bug fix starts with a failing test that reproduces it.
