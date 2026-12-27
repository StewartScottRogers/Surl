# Memcached requirement matrix

The server-side requirements `Surl.Extended.Protocol.Memcached` is to answer, for the `memcached`
and `memcacheds` schemes. Written from the shared specification
[Memcached.md version 1](https://github.com/StewartScottRogers/Surly/blob/485535349/Documentation/Planning/Protocols-In-Work/Memcached.md)
and memcached 1.6.39's `doc/protocol.txt`, as
[ADR-0234](../../Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md)
decides, never from the Curl port. The server is not built yet: "covered by" names the task that is
to build a row and replace its ID with the named test. `n/a: reason` says why a row needs no test.

## The specification's cases, in order on one empty cache

| Case | Request | Reply | Covered by |
| --- | --- | --- | --- |
| M1 | `set greeting 0 0 5` `hello` | `STORED` | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_SpecStorageCommand_GivesTheCommandAndItsData`) |
| M2 | `get greeting` | `VALUE greeting 0 5` `hello` `END` | BL-3045 |
| M3 | `get missing` | `END` | BL-3045 |
| M4 | `add greeting 0 0 5` `again` | `NOT_STORED` | BL-3045 |
| M5 | `set café 7 60 0` and an empty block | `STORED` | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_SpecStorageCommand_GivesTheCommandAndItsData`) |
| M6 | `get café` | `VALUE café 7 0`, an empty block, `END` | BL-3045 |
| M7 | `append greeting 0 0 4` and a line feed with `END` | `STORED` | BL-3045 (reader: `MemcachedCommandReaderTests.ReadDataBlockAsync_M7ValueHoldingALineFeedAndEnd_ReadsExactlyTheDeclaredBytes`) |
| M8 | `get greeting` | `VALUE greeting 0 9` `hello\nEND` `END` | BL-3045 |
| M9 | `set visits 0 0 1` `9` | `STORED` | BL-3045 |
| M10 | `incr visits 1` | `10` | BL-3045 |
| M11 | `decr visits 50` | `0` | BL-3045 |
| M12 | `incr greeting 1` | `CLIENT_ERROR cannot increment or decrement non-numeric value` | BL-3045 |
| M13 | `touch greeting -1` | `TOUCHED` | BL-3045 |
| M14 | `get greeting` | `END` | BL-3045 |
| M15 | `delete visits` | `DELETED` | BL-3045 |
| M16 | `delete visits` | `NOT_FOUND` | BL-3045 |
| M17 | `flush_all` | `OK` | BL-3045 |
| L1 | `version`, the login `alice s3cret` under `auth`, then a command | `CLIENT_ERROR unauthenticated`, `STORED`, the command's reply | BL-3045 |
| L2 | `version`, the login `alice wrong` | `CLIENT_ERROR unauthenticated`, `CLIENT_ERROR authentication failure` | BL-3045 |
| L3 | `get greeting` with no login | `CLIENT_ERROR unauthenticated` | BL-3045 |
| L4 | `version` to a server that needs no login, then a command | `VERSION 1.6.39`, the command's reply | BL-3045 |
| R1 | `get a b c` with `a` and `c` stored | two `VALUE` blocks, `END` | BL-3045 |
| R2 | M1 with `noreply`, and M2, together | M2's reply only | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_R2NoReplyStorageAndGetSentTogether_ReadsBothInOrder`) |
| R3 | `gets`, then two `cas` with its number | `STORED`, `EXISTS` | BL-3045 |
| R4 | `cas` for a missing key | `NOT_FOUND` | BL-3045 |
| R5 | `get` with a 251-byte key | `CLIENT_ERROR bad command line format` | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_R5KeyOf251Bytes_IsRefusedAsABadCommandLine`) |
| R6 | `set greeting 0 0 5` `helloXX` | `CLIENT_ERROR bad data chunk` | BL-3045 (reader: `MemcachedCommandReaderTests.ReadDataBlockAsync_R6TwoBytesOtherThanCrLf_IsUnterminatedAndReadingGoesOnAfterThem`) |
| R7 | `GET greeting`, then M2 | `ERROR`, M2's reply | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_R7UpperCaseName_IsAnErrorAndTheNextCommandIsRead`) |
| R8 | M1 one byte at a time | as M1 | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_R8M1OneByteAtATime_ReadsTheSameCommandAndData`) |
| R9 | `set` with a 251-byte key, and `hello` | `CLIENT_ERROR bad command line format`, `ERROR` | BL-3045 (reader: `MemcachedCommandReaderTests.ReadLineAsync_R9LongKeyOnAStorageLine_LeavesItsDataToBeReadAsALine`) |
| R10 | `get visits` after M10 and M11 | `0` and a space | BL-3045 (store: `MemcachedItemsTests.IncrementAndDecrement_R10ShorterNumberIsPaddedToTheOldLength`) |
| R11 | before login, `add k 0 0 5` `hello` | `CLIENT_ERROR unauthenticated` twice | BL-3045 |
| R12 | before login, `set k 0 0 5` `hello` | `CLIENT_ERROR bad authentication token format` | BL-3045 |
| R13 | `replace`, then `set`, of 1048577 bytes to a stored key | `SERVER_ERROR object too large for cache`; the old value stays, then goes | BL-3045 (store: `MemcachedItemsTests.Set_R13ValuePastTheLimit_IsTooLargeAndRemovesTheOlderItem`) |
| R14 | with an account and anonymous use, L1's login, with `--allow-plaintext-auth` | `STORED`, and no item `auth` | BL-3045 |

## The server

"D2" is decision 2 of ADR-0234, and so on.

| ID | Requirement | Covered by |
| --- | --- | --- |
| Memcached:D2-1 | Lines, words, word counts, numbers and `ERROR`; an `HTTP/` line closes. | `MemcachedCommandLineTests`; the replies on a connection: BL-3045 |
| Memcached:D2-2 | `noreply` silences every reply of a command that takes it, refusals included, and nothing before login. | BL-3045 |
| Memcached:D2-3 | A line past its bound closes with no bytes. | `MemcachedCommandReaderTests.ReadLineAsync_LineWithNoEndPastMaxLine_IsTooLong`; the close and the note: BL-3045 |
| Memcached:D3-1 | Every command of the spec, `cas` numbers, `append`, `prepend`, `incr`, `decr` and expiry. | `MemcachedItemsTests` |
| Memcached:D3-2 | A value past its limit, `--max-filesize` included, is read and dropped without being held. | `MemcachedItemsTests.MaxValueByteCount_IsTheSmallerOfOneMebibyteAndANonZeroMaxFilesize`, `MemcachedCommandReaderTests.DiscardDataBlockAsync_OversizedBlock_DropsItAndItsTwoBytesUnchecked` |
| Memcached:D3-3 | 64 MiB and 1000000 items, expired items holding no room, and the replies at a bound. | `MemcachedItemsTests.Set_PastSixtyFourMebibytesOfKeysAndValues_IsOutOfMemory`, `MemcachedItemsTests.Set_PastAMillionItems_IsOutOfMemory`, `MemcachedItemsTests.Store_WhenOnlyExpiredItemsHoldTheRoom_RemovesThemAndStores`; the replies: BL-3045 |
| Memcached:D3-4 | `flush_all` with and without a delay. | `MemcachedItemsTests.FlushAll_WithNoPositiveDelay_RemovesEveryItemNow`, `MemcachedItemsTests.FlushAll_WithADelay_RemovesAtThatInstantWhatWasStoredBeforeIt` |
| Memcached:D4-1 | A retrieval refuses a long key before writing, and streams its blocks. | BL-3045 |
| Memcached:D5-1 | Login before use; the plain-text rule; a right login under `auth` is stored nowhere. | BL-3045 |
| Memcached:D6-1 | No password reaches the log or the event stream, however the bytes are split. | BL-3045 |
| Memcached:D7-1 | `version`, `verbosity`, `quit`, and `stats` and its arguments. | BL-3045 |
| Memcached:D8-1 | One `memcached` store change for each item changed, naming its exchange, and none when nothing changes. | BL-3046 |
| Memcached:D9-1 | `delay`, `drop`, `error`, `out-of-space` and `refuse-login`. | BL-3045 |
| Memcached:D10-1 | Head and idle timeouts, and `ERROR Too many open connections`. | BL-3045 |
| Memcached:D11-1 | Seeds, reads, listings, reset to the kept seeds, snapshot and restore in the library. | BL-3046 |
| Memcached:D1-1 | `memcached` and `memcacheds` from `surl`, `Surl.Api` and `surl-mcp`: port 11211, exit 58 without a certificate, off under `SURL_EXTENSIONS=0`, reset and snapshot with the other stores. | BL-3047 |
| Memcached:D11-2 | `set_item`, `read_item`, `list_items`, `SurlServer.MemcachedItems` and the start-time seeds, reached from `Surl.Api`, `surl-mcp` and the control endpoint. | BL-3048 |
| Memcached:D13-1 | libmemcached and `Cache::Memcached::Fast` work against Surl, with a login, over TCP and through TLS. | BL-3049 |
| Memcached:meta | The meta commands. | n/a: not in the spec's version 1; answered `ERROR` (BL-3045) |
| Memcached:binary | The binary protocol and SASL. | n/a: not in the spec's version 1 |
| Memcached:udp | UDP. | n/a: not in the spec's version 1 |
| Memcached:evict | Removing old items to make room, and management commands. | n/a: not in the spec's version 1 |
| Memcached:C1-C6 | The spec's cases C1 to C6. | n/a: they are the client's alone |
