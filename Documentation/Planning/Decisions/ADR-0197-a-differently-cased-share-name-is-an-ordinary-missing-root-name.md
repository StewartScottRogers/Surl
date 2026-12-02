# ADR-0197 — A share name spelled in a different case is an ordinary root name that holds nothing

- **Status:** Accepted
- **Date:** 2026-12-02
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-02, in BL-2220.
- **Amends:** [ADR-0102](ADR-0102-what-the-mail-file-message-and-group-options-mean-to-the-shared-stores.md)
  decision 2.1 and [ADR-0194](ADR-0194-to-a-caller-who-may-not-read-a-share-its-name-is-an-ordinary-root-name-kept-apart.md).

## Context

ADR-0102 decision 2.1 keeps the root's own entry named like a share unreachable. `ContentStore` looked a first
segment up among the share names ordinally, so with a share `team`, `/TEAM` was not a share and mapped to
`<root>/TEAM`. On a disk that ignores case (Windows, macOS) that is the shadowed `<root>/team`: the entry was
reachable over every protocol under a different spelling. For a caller denied the share, `/team` led to
`<root>/.surl/hidden-share-names` (ADR-0194) and `/TEAM` to the root, so the two also answered differently.

## Decision

**A first path segment that equals a share's name ignoring case, without being the name itself, is a root name
that is not there, for every caller and on every disk: it maps into `<root>/.surl/hidden-share-names`, as a name
denied to the caller does.**

1. Shares keep matching ordinally: `/TEAM` is never the share. Only the share's exact name reaches it.
2. The rule does not ask the disk whether it ignores case. The answer is the same on Windows, Linux and macOS,
   so a test and a peer see one behaviour, and no probe of the file system is added to the seam.
3. The cost: on a case-sensitive disk a root entry `TEAM` beside a share `team` is now unreachable too, as `team`
   already is. A deployment that needs both names renames one of them.
4. Callers who may read the share and callers who may not get the same answer, since neither is naming the share.
   On a case-insensitive disk `/TEAM` and a denied caller's `/team` share the one hidden entry, as the disk's own
   case rules make them.

## Consequences

- `ContentStore.Map` holds the share names ignoring case beside the ordinal lookup.
- A `Surl.Content.UnitTests` test over a case-insensitive file-system fake shows `/TEAM` does not read, list or
  change the root entry `team`.
