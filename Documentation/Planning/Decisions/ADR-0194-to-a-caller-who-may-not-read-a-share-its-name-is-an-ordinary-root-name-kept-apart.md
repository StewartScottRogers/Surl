# ADR-0194 — To a caller who may not read a share, its name is an ordinary root name, kept apart

- **Status:** Accepted
- **Date:** 2026-11-28
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-28, in BL-2137.
- **Amends:** [ADR-0102](ADR-0102-what-the-mail-file-message-and-group-options-mean-to-the-shared-stores.md)
  decision 2.3 and [ADR-0031](ADR-0031-where-surl-keeps-uploads-state-and-generated-files.md) decision 5.

## Context

ADR-0102 decision 2.3 answers a share the caller may not read as missing, so a peer cannot learn that it
exists. The content store did that for reads, but refused every write. Under `--allow-uploads`, an upload to
`/team` got `NotPermitted` where an upload to `/nothing` was written; creating the folder and renaming onto the
name differed the same way, and so did every path below it when the root held a folder `team`. One write told a
peer which names were shares.

ADR-0102 decision 2.1 also keeps the root's own entry named `team` unreachable while the share exists, so such a
write cannot simply go to the root.

## Decision

**To a caller who may not read a share - no grant, or a scheme `protocols=` excludes - the share's name is a
root name like any other that holds nothing of the share's or of the root's.**

1. **Where it leads.** `/<share>` and every path below it map into `<root>/.surl/hidden-share-names`, on the
   served root's file system, under every rule of the root (exposure options, segment refusals, `--allow-uploads`,
   `--max-filesize`, the fault plan). Reads, listings and writes therefore answer exactly as at a missing name:
   an upload to `/<share>` is written, a folder is created, a rename onto or from it between root names is done,
   and a path below it needs the folder to have been created first.
2. **Both writes get success.** An upload to `/<share>` and one to `/nothing` are both written, and both are read
   back and listed afterwards, because refusing one and not the other reveals the share, and so does accepting
   one and then not holding it.
3. **Kept apart.** All callers denied a share see the same entries there, as they would at a root name. No caller
   who reads the share ever sees them, the share and the root's own entry are never touched, and a rename from
   there into a share is `NotPermitted`, as from the root.
4. **Names.** A change there is published under its request path, `/<share>/...`.
5. **On disk.** With `--directory` the entries are real files under `.surl`, kept across runs like any upload; in
   memory they go with a reset and are part of a snapshot. The folder is created only when such a caller first
   writes a name. The abandoned-upload sweep (ADR-0150) covers it. A request for `/.surl/...` is still refused:
   ADR-0031 decision 5 now has this one folder, served only under the share names that lead into it.

## Alternatives considered

- **Refuse both**, so that the root takes no new top-level name from a caller denied any share. `-T file
  ftp://host/` into the root would stop working for every protocol a `protocols=` share excludes.
- **Accept the upload and keep nothing.** The upload ends the same way, but reading the name back still tells it
  apart, and a server that answers "stored" would be lying to the test that uses it.
- **Show such a caller the root's own entry of that name.** It needs no new folder, but adding `--share-access`
  would then open an entry that was unreachable.

## Consequences

- No server gains a reply and no byte sent to upstream curl changes: the store's results for these writes are the
  ones it gives for a missing name, and each server already has a reply for them. A folder create below a hidden
  name is now `NoSuchDirectory`, not `NotPermitted`.
- A test watching the event stream sees a change named `/<share>` for an outsider's write; the test's own view
  (`MapRequestPathForTheTest`) of that name is the share.
- Still told apart, outside this decision's store rules:
  - The Cloud Storage server keys no metadata for a first segment that names a share, whoever
    asks, so an object a denied caller stores under it keeps no user metadata and records no folder object, and a
    Cloud Storage metadata update of it is `403` (BL-2222). S3 and Azure Storage key it as
    Amendment 1 says.
  - On a case-insensitive disk a differently cased name reaches the root, not this folder (BL-2220).
  - On disk a write under the name does not change the served root directory's last write time, as one at a
    missing name does (BL-2224).

## Amendment 1 — Object metadata under a hidden share's name has its own key (2026-11-29, BL-2219)

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"). Amends
[ADR-0108](ADR-0108-how-the-s3-server-answers-s3.md) Amendment 2 point 6 and Amendment 3 points 4 and 5.

**Context.** The object metadata index keys a file by its path under the served root, and S3 gave no key whenever the
first segment named a share. A denied caller's `x-amz-meta-*`, `Content-Type` and folder objects under that name
were therefore dropped, which told the name apart from a root name.

**Decision.**

1. `ContentStore.ObjectMetadataKeyFor(path, caller)` is the one place that says what an object's key is. A path
   whose first segment names no share is its own key. Under the name of a share the caller may not read, the key is
   `.surl/hidden-share-names/` and the path, which is where the file is. Under a share the caller may read there is
   no key, as before.
2. `ObjectMetadataIndex` takes, stores and loads such keys. `IsValidKey` and `IsValidFolderObjectKey` still refuse
   them: they judge a path a client named, so no request that names `.surl` can reach one.
3. A change to one is published under the path, `/<share>/...` (decision 4 above).
4. S3, Azure Storage and Cloud Storage use this (BL-2219, BL-2223, BL-2222). Cloud Storage's `GcsIndexKey` asks
   `ContentStore.ObjectMetadataKeyFor` for every operation, so under a hidden share's name a denied caller's object
   keeps its metadata, takes a JSON patch or update and records a folder object, keyed under
   `.surl/hidden-share-names/` as under a root name, apart from the share's files and the root entry the share
   shadows. A file in a share the caller may read still has no key. Cloud Storage percent-decodes a `--bucket`
   content path before keying it (BL-2295), as S3 does (decision 5).
5. S3 percent-decodes a `--bucket` content path before asking for a key. The path is held encoded, so a bucket
   under a folder such as `my photos` was keyed as `my%20photos`, a file that is not there: `NoSuchKey`.

**Alternatives considered.**

- **Key it by the path alone.** That is the key of the root's entry of that name, which the share only shadows; an
  outsider's upload would replace its metadata.
- **A second index for hidden names.** Two index files, two bounds and two sets of reset and snapshot rules for what
  one key prefix does.

**Consequences.**

- The index file's format and version are unchanged; its keys may now start with that prefix. A `surl` older than
  this amendment refuses to load such an index (`not an object metadata index`).
- These entries count towards `MaxEntries` like any other.
- No byte sent to upstream curl changes: upstream curl has no `s3` (ADR-0083).

## Amendment 2 — A change at a hidden name moves the root's last write time as a missing name does (2026-12-02, BL-2224)

Decided by Claude under Stewart's delegation.

**Rule.** On a file system that stamps a directory when an entry directly in it is made, removed or renamed, a
change at a hidden share's name (write, append, session commit, folder create or remove, delete, rename) happens in
`.surl/hidden-share-names`, so only that folder would move, and a caller who stats `/` before and after (SFTP `stat`,
FTP `MLST`) could tell it from a missing name, which moves the root. The store therefore reads the folder's last
write time before such a change and, when the change moved it, gives the served root the folder's new time. A file
system that never stamps a directory itself (the in-memory one) shows no movement, so the root stays as it is, as it
does for a missing name. A time that cannot be read or set is left as it is, never thrown.

**Alternatives considered.**

- **Always set the root's time after a hidden-name change.** On the in-memory file system that moves the root for a
  hidden name only, which is the tell the rule removes.
- **Set the root's time to the clock's now.** It would need a second source of time beside the file system's own and
  could differ from what the file system stamps a missing name with.

**Consequences.** `HiddenShareNamesFolderWatch` does the reading and setting; `Surl.Content.UnitTests` proves it
over a file system that stamps directories. No byte sent to upstream curl changes.
