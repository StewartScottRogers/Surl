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
  - The object servers key no metadata for a first segment that names a share, whoever asks, so an object a denied
    caller stores under it keeps no user metadata and records no folder object, and a Cloud Storage metadata
    update of it is `403` (BL-2219 S3, BL-2222 Cloud Storage, BL-2223 Azure Storage).
  - On a case-insensitive disk a differently cased name reaches the root, not this folder (BL-2220).
  - On disk a write under the name does not change the served root directory's last write time, as one at a
    missing name does (BL-2224).
  - The OCI registry checks a file's digest on every read under a share's name but caches the check by
    file stamp under a missing name, so a file another protocol replaces keeping its length and last
    write time is answered absent under the first and served under the second (BL-2257).
