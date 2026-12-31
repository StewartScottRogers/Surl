# Surl.Content.UnitLibrary

The content store every file-serving protocol server shares (ADR-0002): maps a request
path onto the served root (the data directory with `--directory`, an in-memory file
system without it, ADR-0031), lists directories, names media types, reads byte ranges,
reports sizes and modification times, decides where uploads and appends land, and
deletes, renames, creates and removes entries for FTP (`ContentChangeResult`, ADR-0052
decision 8), and for SCP and SFTP reports a file's or a directory's status, sets its last
write time, renames without replacing, and opens random-access uploads
(`OpenUploadAsync` and its `ContentUploadSession`, written and read at any offset, resized,
committed over the target or discarded) (ADR-0054 decision 14), every write needing
`--allow-uploads`. It stands where a
file protocol library stands in the Curl port: `file://` has no wire and no server, so
what curl's `file` scheme reads locally, Surl serves remotely through this library.

This library references `Surl.Protocol.Abstractions.UnitLibrary` and nothing else
(ADR-0002); protocol servers may reference it.

A request path can never reach outside the served root. Every escape - `..`, its
percent-encoded forms, absolute paths, drive letters, UNC paths, symbolic links that point
out - has a test that proves it is refused. Never touch the disk directly: work through
the injected file-system seam, `IContentFileSystem`, so the tests need no disk.
It has two production implementations. `DiskContentFileSystem` is the only class here that
touches the disk: each member is a thin call into `System.IO`, excluded from coverage with
a justifying comment, and proved by the `Integration` tests in `DiskContentFileSystemTests`.
`InMemoryContentFileSystem` holds files and directories in memory (ADR-0031 decision 4):
safe for concurrent use, bounded by `MaxTotalBytes`, fully covered by the fast tests in
`InMemoryContentFileSystemTests`, and never touching the disk. `surl` serves it when no
`--directory` is given, and `DiskContentFileSystem` when one is.

A read-only file (ADR-0198, built by BL-2321) is `IContentFileSystem.IsReadOnlyFile` (default
false): the Windows attribute or a missing owner-write bit on disk, a per-file flag in memory,
which `InMemoryContentFileSystem` records and only `ContentStore` enforces, once, on every
platform. No peer replaces, appends to, resizes, deletes or renames onto one: each answers the
existing `NotPermitted` (an opening or a rename that refuses any existing file still answers
`Exists`), an upload before a temporary file is created, a byte is read or the fault
plan asked, and again before the rename. `ContentStore.IsReadOnlyFile(mapping)` is what a protocol
asks before it answers. An `UnauthorizedAccessException` the seam throws while an upload is staged
or renamed is `NotPermitted` too (`ContentStore.UploadStaging.cs`); the caller's source stream's,
and every other exception, goes on. A refused upload publishes nothing.
`ContentDirectoryEntry`, `ContentEntryStatus` and `ContentFileStatus` carry `IsReadOnly` (an
`init` property, false for a directory). A test marks and unmarks a file with
`ContentStore.SetFileReadOnlyForTheTest(requestPath, isReadOnly)` (`Done`, publishing
`MadeReadOnly` or `MadeWritable`; `Absent` when no file is there; `NotSupportedException` on a seam
without `SetFileReadOnly`). The test is not held to the mark: a seed over a read-only file leaves a
writable one (a refused seed leaves the mark), and `DeleteFileForTheTest` deletes it. Snapshots
carry the mark, a restore puts it back, a reset returns the configured one.

`.surl` as the first segment of a request path is the data directory's service-state
folder (ADR-0031 decision 5) and is never served: `ContentStore` answers a read of it or
anything under it as missing, leaves it out of the root's listing, refuses an upload into
it with `ContentUploadResult.NotPermitted` (and a new name in it, from `CreateDirectory` or
`RenameEntry`, with `ContentChangeResult.NotPermitted`), and treats a symbolic link resolving into it as
missing - whatever `ContentExposureOptions.ServeDotFiles` and `FollowSymbolicLinks` say.
The match is case-insensitive on every platform and whole-segment only: `.surlx`,
`.surl-upload-<guid>` and `sub/.surl` are ordinary dot-files. Never weaken this rule; the
rule holds in memory too, so an upload can never create a `.surl`. The one folder under it that
content is served from is `.surl/hidden-share-names`, reached only through the name of a share
the caller may not read (ADR-0194, below), never through a path that names `.surl`.

Named shares and buckets (ADR-0102 decisions 2.1 and 2.4, built by BL-655) arrive through the
`shares` and `buckets` parameters of `ContentStore`'s constructor as `ContentShare` (name, full
path, its own `IContentFileSystem`, `IsReadOnly`, `Schemes`; null is every scheme) and
`ContentBucket` (name, content path). A first request segment naming a share maps the rest inside the share,
under every rule of the root (exposure options, segment refusals, no escape through a link,
`.surl` hidden); the share shadows the root entry of its name for every scheme. A lookup
names its scheme with `MapRequestPathForScheme`; a share the scheme does not see, and any
share with `Schemes` set to a lookup through `MapRequestPath` (no scheme), is answered as
a name that is not there (see hidden share names, below). A `readonly` share makes every write `NotPermitted`; a rename never crosses between
the root and a share or between two shares (`NotPermitted`), and a share's own directory can be
neither renamed nor removed. The root's listing shows each share the scheme sees whose
directory exists. Only `MapBucketRequestPath` reads bucket names, replacing a first segment
that names a bucket with its content path. Overlap between shares and `--directory` is
checked at start by the composition, not here. Each mapping carries its container (internal
`ContentContainer`), so every operation reaches the right file system.

Share access (ADR-0102 decision 2.2, built by BL-656): `ContentShare.Grants` maps account
names (ordinal) and `ContentShare.EveryoneMember` (`@everyone`) to `ContentShareAccess.Read`
or `ReadWrite`; null is a share no `--share-access` names, open as the root is. A share with
grants is closed to every account not granted and every anonymous caller not reached through
`@everyone`; an account gets the wider of its own grant and `@everyone`'s. Servers pass who
asks as a `ContentCaller` (`ForAccount(name, scheme)` or `Anonymous(scheme)`) to
`MapRequestPathForCaller` or `MapBucketRequestPathForCaller`. A share the caller may not read
is answered as a name that is not there, and it leaves the root listing (hidden share names,
below), and in a share it may only read every write is `NotPermitted`, ANDed with `--allow-uploads`
and `readonly`. The lookups that name no caller (`MapRequestPath`, `MapRequestPathForScheme`,
`MapBucketRequestPath`) are answered as an anonymous caller, so with no grants configured they
behave exactly as before, and with grants they never open a closed share. The root has no
access rows.

Hidden share names (ADR-0194, BL-2137): for a caller who may not read a share, `/<share>` and
everything below it map into `<root>/.surl/hidden-share-names` (an internal `ContentContainer`
on the root's file system whose `RenameBoundary` is the root's), so every read, listing and
write - upload, append, upload session, folder create, delete, rename between root names -
answers as at a missing root name, and never touches the share or the root entry it shadows.
Never answer one write there differently from a missing name: that tells a peer the share exists.
All denied callers see the same entries; callers who read the share never do. Events publish the
request path. The folder is created only when such a caller writes a name directly in it, the
abandoned-upload sweep covers it, and reset and snapshots treat it as any in-memory content.

Object metadata keys (ADR-0194 Amendment 1, BL-2219): `ContentStore.ObjectMetadataKeyFor(path, caller)`
says what key `ObjectMetadataIndex` keeps an object under - the path itself under a root name,
`.surl/hidden-share-names/` and the path under a share the caller may not read, none under a share
the caller reads. The index stores and loads the prefixed keys and publishes their changes under
the path alone; `IsValidKey` and `IsValidFolderObjectKey` judge client-named paths and still refuse
them. S3 and the OCI registry ask the store for their keys; Azure Storage and Cloud Storage still
build theirs from `Shares` and give none under a share's name.

Stand-in events and faults (ADR-0124 decisions 1 and 4, ADR-0129, built by BL-789):
`ContentStore`'s constructor that takes `shares` and `buckets` also takes optional `events`
(`ISurlEventPublisher?`) and `faults` (`IFaultPlan?`) (null: publish nothing, find nothing), held
in internal `ContentStoreEventsAndFaults`, and optional `sweepClock` (`TimeProvider?`): when given,
the constructor calls `RemoveAbandonedUploadFiles` with it before it captures the configured state
(ADR-0150); null sweeps nothing.
After each change it publishes one `StoreChangedEvent` (`Content`, `ExchangeId` the `ContentCaller.ExchangeId` that made it, set with `WithExchange(long)`, else null; seeds, reset and restore are null; BL-872): `Written`
with the file's whole length (write, append, committed session), `Deleted` (file or empty
folder), `Renamed` with `PreviousName` (one event), `Created` (folder). `Name` is the request
path, `/`-separated, a share's name first, never a host path; a refused or failed change
publishes nothing. Before an upload writes and before a session commits it asks the plan at a
`StoreWrite` point (`Path` the name, `Scheme`, `ListenUrl`, `Account` and `ExchangeId` from the `ContentCaller`; `ContentCaller.ForExchange(exchange, account)` fills ExchangeId, ListenUrl and Scheme, ADR-0168); an
`OutOfSpace` rule answers `ContentUploadResult.TooLarge` without reading a byte and publishes
`FaultAppliedEvent`; a session whose commit it refused, or that `RefuseIfOutOfSpaceAsync` refused before the first write (SFTP, SCP and SMB, ADR-0129 Amendment 2, BL-2544), has `WasRefusedAsOutOfSpace` true, so a protocol
answers its own no-space reply (SMB `ERRHRD/ERRdiskfull`, SFTP and SCP "No space left on device", HTTP 507,
BL-2534) and a limit's `TooLarge` keeps its own (BL-2534). `ObjectMetadataIndex` takes an optional publisher too and publishes
`MetadataStored` (`/` and the key, without the hidden share names' prefix) for each `Stored` outcome. The object-storage servers call the overloads of `StoreAsync`, `StoreFolderObjectAsync` and
`ForgetFolderObjectAsync` that take a `ContentCaller`, so the change names its exchange (BL-3001); the overloads without
one are for the test's own changes, which name none.

Store control for a test stand-in (ADR-0124 decision 3, built by BL-800), in `ContentStore.Control.cs`:
`SeedFileAsync(requestPath, stream)` and `SeedFolder(requestPath)` are the test's own writes - no
`--allow-uploads`, no share access, `readonly` or scheme limit, never the fault plan - creating each missing
folder above, through the upload's write (`MaxUploadBytes` gives `TooLarge`); `.surl`, a hidden path, a trailing
`/` on a file and a file in the way are `NotPermitted`, a refused path throws `ArgumentException`; each folder
created and each file publishes `Seeded`. `ResetAsync(index)`, `TakeSnapshotAsync(index)` and
`RestoreAsync(snapshot)` work only while `IsControllable` - the root and every share in an
`InMemoryContentFileSystem` and the index not persisted - else `InvalidOperationException`, so a test never empties
a real directory (seeding a disk store is allowed). The configured state is what the in-memory file systems held
when the store was made (a host's start files), captured in the constructor, plus every share's folder and every
bucket's content path as a folder, with no object metadata. `InMemoryContentFileSystem.CaptureContents` /
`ReplaceContents` (internal) copy and swap every entry under its lock, sharing byte arrays (never mutated once
committed) and leaving out a file with a write stream open, so an upload in progress is not snapshotted and fails
at its next write or its commit. A `ContentStoreSnapshot` is opaque, restored only by the store that took it
(`ArgumentException` otherwise), and reports `ByteCount` for a host's `MaxSnapshotBytes`. Reset and restore
publish one `Reset` or `Restored` change named `/`; a snapshot publishes nothing.

Media types (ADR-0142, built by BL-686): `ContentMediaTypes.Of(path)` names a file's media type
from the extension of the path's last segment - 36 extensions in a fixed table, any case, no
`charset` - else `ContentMediaTypes.Unknown`, `application/octet-stream`. The HTTP server's
`Content-Type` and every object server's default use it; the table only grows.

`ObjectMetadataIndex` keeps what a file system cannot hold for the object-storage servers
(S3, Azure Storage, Cloud Storage, the OCI registry; ADR-0100 decision 2.3, built by BL-636):
the six header fields set at upload (the sixth, `Content-MD5`, Azure's unchecked
`x-ms-blob-content-md5`, BL-736), user metadata, the ETag and GCS's generation and metageneration
(`ObjectMetadata.Metageneration`, null is 1; `ObjectProperties.Metageneration`, 1 for a file with no
entry; ADR-0148 decision 3, BL-1045), keyed by
the file's path relative to the served root (`bucket/x/y`) and stamped with the file's length
and last write time. A stamp that no longer matches - the file was overwritten, renamed or
deleted through the content store by any protocol - makes the entry absent: the file answers
the defaults (the `Content-Type` `ContentMediaTypes.Of` names from the key, no user metadata, the quoted lower-case hexadecimal MD5 of
its bytes as ETag, cached on first read, and its last write time in microseconds since the
Unix epoch as generation). Bounds: `MaxEntries` (default 100000, `MetadataIndexFull`, stale
entries dropped first) and `MaxMetadataBytes` (default 8192, the UTF-8 bytes of the header
fields and user metadata names and values, `MetadataTooLarge`). With a data directory it is
`<root>/.surl/objects/index`, rewritten whole through `.index-<guid>` and
`MoveFileReplacing`, loaded by `LoadAsync` (malformed: `ObjectMetadataIndexLoadException`,
reason `not an object metadata index`); a failed write is returned as `StorageFailure`, never
thrown. Only the wait for its lock and the hashing can be cancelled: once an entry is added, replaced
or forgotten in memory, the file is written with no token and the change published (BL-2971). Its
byte format is pinned in `ObjectMetadataIndexFormat`'s remarks: the header
`SURL-OBJECT-INDEX-4` and LF, a 4-byte entry count, then entries in strictly ascending ordinal
key order - key, length (8, signed), last write UTC ticks (8, signed), generation (8, signed),
metageneration (8, signed, at least 1), ETag, the six header fields (empty is absent), a 2-byte user-metadata count and its name and
value pairs in strictly ascending ordinal order of name, then the cached CRC-32C (1 byte: 0 for none, or 1 and 4 bytes, unsigned; `Crc32cChecksum`, `ObjectMetadata.Crc32c`, `ObjectProperties.Crc32c`; BL-773); every string is a 2-byte UTF-8
length then its bytes, every integer big-endian. An index written before BL-736 starts
`SURL-OBJECT-INDEX-1`, holds five header fields per entry and is still read, its entries with
no `Content-MD5`; one starting `SURL-OBJECT-INDEX-2` has no metageneration and reads back as 1; one starting `SURL-OBJECT-INDEX-3` has no CRC-32C and reads back with none; the next
write rewrites any of them as version 4. A first read computes the MD5 and CRC-32C in one read of the file; a store that names an ETag keeps the CRC-32C it names, else none.

Folder objects (ADR-0108 Amendment 3, BL-728): `StoreFolderObjectAsync` records a folder a
client put as an object (S3's zero-byte `x/`) under the folder's key and a final `/`
(`IsValidFolderObjectKey`), with length 0, the empty-body MD5 ETag by default, and the folder's
last write time when stored. It lasts while the folder exists, whatever is written inside;
`ReadFolderObjectsAsync` answers every one whose folder is still there and drops the rest, and a
full index drops them first. The index file holds them as ordinary entries; `ReadAsync` and
`StoreAsync` never take a folder key. `ForgetFolderObjectAsync` (BL-930) drops one whether or not its
folder holds keys, rewrites the index file and publishes `Deleted` (`/` and the key, without the
hidden share names' prefix).

Verified digests (ADR-0115 decision 2.1, BL-865): `RecordVerifiedDigestAsync(key, digest, hashedStatus)`
records that a file hashed to a content digest, only while the file's stamp still equals the
`ContentFileStatus` read before hashing; `IsDigestVerifiedAsync(key, digest)` answers true while the
stamp still matches, and drops a stale record. They sit beside the entries in memory only - never in
the index file, never counted in `Count` - at most `MaxEntries` of them (stale ones dropped first,
then a new key is not recorded), and a reset or restore forgets them. The OCI registry uses them so a
blob is hashed once per stamp.

Owners and groups (ADR-0241 decision 2, BL-3111), in `ContentStore.Ownership.cs`: each file and directory has an
`OwnerId` and `GroupId`, unsigned 32-bit, both 0 until set, carried by `ContentDirectoryEntry`, `ContentEntryStatus`
and `ContentFileStatus`. The record is the store's own: never an access check, never read from or written to the host
(`IContentFileSystem` has no owner member). `SetOwner(mapping, ownerId, groupId)` is a peer's change: `Absent` for a
missing or hidden entry, then `NotPermitted` without `--allow-uploads`, in a `readonly` share or one only readable to
the caller, or past `MaxOwnerRecords` (100000); a read-only file allows it; a change publishes `OwnerChanged` with the
exchange's ID, and setting what is there publishes nothing. `SetOwnerForTheTest` needs no uploads or share access and
publishes with no exchange each time. Records are keyed by the request path (under `.surl/hidden-share-names/` for a
caller who may not read the share). A rename moves them, a directory's with everything below, and drops a replaced
target's; a delete or folder removal drops them; overwriting, appending and resizing keep them; a snapshot carries
them, a restore puts them back and a reset forgets them.

They live in memory only until a host calls `LoadAndPersistOwnersAsync` (BL-3131, `ContentStore.OwnerPersistence.cs`),
as `surl` does for `--directory`: it loads `<served root>/.surl/owners` and rewrites it whole after every change of a
record, through `.owners-<guid>` and `MoveFileReplacing`. A change that touches no record writes nothing. A failed
rewrite keeps the change in memory and `SaveUnsavedOwners` writes again, throwing `IOException` when it still fails; a
file that cannot be read or parsed is `OwnerRecordsLoadException`. Its bytes are pinned in `OwnerRecordsFormat`'s
remarks. Like everything under `.surl`, it is never served.

Entity tags (ADR-0213 decision 4, BL-2651): `ContentFileStatus.StrongETag()` formats a file's strong tag, its last-write
UTC ticks and its length in lower-case hexadecimal, in quotes. The HTTP server's `ETag` field and WebDAV's `getetag`
property both call it, so they cannot disagree.

Peer links (ADR-0242, BL-3112), in `ContentStore.Links.cs`: a link is a record of the store's own (absolute request
path, time made, at most `MaxPeerLinks` 10000), keyed as owners are; nothing is ever made on the host. Only while
`ContentExposureOptions.AllowPeerLinks` is on (off by default) can one be made. `CreateLink(mapping, utf8Target)`
(needs `--allow-uploads` and write access where the link is) and `CreateLinkForTheTest` answer a `ContentLinkResult`;
`ReadPeerLinkTarget`/`ReadLinkForTheTest`, `GetPeerLinkStatus`, `ListPeerLinks` and `ListPeerLinksWhateverTheListingSwitchSays` (for a recursive delete, which removes dangling links with listings off) read the link itself. A hidden link
path answers `NotPermitted` before its directory is looked for. Every mapping follows at most 8 links, mapping the
target again for the same caller; a ninth is answered as hidden. A record counts only where nothing real is. A mapping
whose last segment is a link remembers it (`ContentPathMapping.PeerLink`), so `DeleteFile` and both renames act on the
link (`DeleteFileAfterLinks` deletes the target instead, for a server taking back an upload whose metadata it refused; an object server keys metadata it writes with `ObjectMetadataKeyAfterLinks`), `RemoveEmptyDirectory` answers it as absent, and `CreateDirectory` and an exclusive open answer `Exists`; every
other operation acts on the target. Listings show a link as its target with `ContentDirectoryEntry.IsPeerLink` and
leave a dangling one out. `LinkCreated` is published when one is made, `Deleted` and `Renamed` name the link. Snapshots
carry links, a reset returns none. `LinkClock` gives the time made. The recursive walks of WebDAV and the object-storage servers do not enter a directory link (BL-3188).

They live in memory only until a host calls `LoadAndPersistLinksAsync` (BL-3187, `ContentStore.LinkPersistence.cs`), as
`surl` does for `--directory`: it loads `<served root>/.surl/links` and rewrites it whole after every change of a link,
through `.links-<guid>` and `MoveFileReplacing`; a failed rewrite is retried by `SaveUnsavedLinks`, and a file that
cannot be read or parsed is `LinkRecordsLoadException`. With `AllowPeerLinks` off the file is checked, not held,
followed or rewritten. Its bytes are pinned in `LinkRecordsFormat`'s remarks. The file is input no one vouches for: a
key or target that is not a path the store could have written is refused, so a tampered file never leaves the root.

`ContentStore.RequestPathThroughPeerLinks(requestPath, caller)` (BL-3222) says which request path names a resource once
every peer-made link is followed; WebDAV keys dead properties and locks by it.
`ContentStore.DoPlacesOverlap(source, followsSourceLink, destination)` (BL-3212, `ContentStore.Overlap.cs`) says whether
a copy or a move would take an entry onto or into itself once peer-made links are followed; WebDAV `COPY` and `MOVE` use it.
