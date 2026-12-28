# Memcached requirement matrix

The server-side requirements `Surl.Extended.Protocol.Memcached` answers, for the `memcached`
and `memcacheds` schemes. Written from the shared specification
[Memcached.md version 4](https://github.com/StewartScottRogers/Surly/blob/305f699db/Documentation/Planning/Protocols-In-Work/Memcached.md)
and memcached 1.6.39's `doc/protocol.txt`, as
[ADR-0234](../../Planning/Decisions/ADR-0234-how-the-memcached-server-answers-memcached-and-memcacheds.md)
decides, never from the Curl port. "Covered by" names the test that proves the row. `n/a: reason` says why a
row needs no test.

## The specification's cases, in order on one empty cache

| Case | Request | Reply | Covered by |
| --- | --- | --- | --- |
| M1 | `set greeting 0 0 5` `hello` | `STORED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M2 | `get greeting` | `VALUE greeting 0 5` `hello` `END` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M3 | `get missing` | `END` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M4 | `add greeting 0 0 5` `again` | `NOT_STORED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M5 | `set café 7 60 0` and an empty block | `STORED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M6 | `get café` | `VALUE café 7 0`, an empty block, `END` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M7 | `append greeting 0 0 4` and a line feed with `END` | `STORED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M8 | `get greeting` | `VALUE greeting 0 9` `hello\nEND` `END` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M9 | `set visits 0 0 1` `9` | `STORED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M10 | `incr visits 1` | `10` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M11 | `decr visits 50` | `0` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M12 | `incr greeting 1` | `CLIENT_ERROR cannot increment or decrement non-numeric value` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M13 | `touch greeting -1` | `TOUCHED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M14 | `get greeting` | `END` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M15 | `delete visits` | `DELETED` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M16 | `delete visits` | `NOT_FOUND` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| M17 | `flush_all` | `OK` | `MemcachedServerSpecCaseTests.M1ToM17_InOrderOnOneEmptyCache_AreAnsweredByteForByte` |
| L1 | `version`, the login `alice s3cret` under `auth`, then a command | `CLIENT_ERROR unauthenticated`, `STORED`, the command's reply | `MemcachedServerSpecCaseTests.L1_VersionThenLoginThenCommand_IsUnauthenticatedThenStored` |
| L2 | `version`, the login `alice wrong` | `CLIENT_ERROR unauthenticated`, `CLIENT_ERROR authentication failure` | `MemcachedServerSpecCaseTests.L2_WrongPassword_IsAnAuthenticationFailureAndTheConnectionMayTryAgain` |
| L3 | `get greeting` with no login | `CLIENT_ERROR unauthenticated` | `MemcachedServerSpecCaseTests.L3_CommandWithNoLogin_IsUnauthenticated` |
| L4 | `version` to a server that needs no login, then a command | `VERSION 1.6.39`, the command's reply | `MemcachedServerSpecCaseTests.L4_NoLoginNeeded_VersionIsAnsweredAndTheCommandRuns` |
| R1 | `get a b c` with `a` and `c` stored | two `VALUE` blocks, `END` | `MemcachedServerSpecCaseTests.R1_GetOfThreeKeys_AnswersTheTwoStored` |
| R2 | M1 with `noreply`, and M2, together | M2's reply only | `MemcachedServerSpecCaseTests.R2_NoReplyStorageAndGet_AnswersTheGetOnly` |
| R3 | `gets`, then two `cas` with its number | `STORED`, `EXISTS` | `MemcachedServerSpecCaseTests.R3AndR4_CasWithTheNumberGetsGave_StoresOnceAndAMissingKeyIsNotFound` |
| R4 | `cas` for a missing key | `NOT_FOUND` | `MemcachedServerSpecCaseTests.R3AndR4_CasWithTheNumberGetsGave_StoresOnceAndAMissingKeyIsNotFound` |
| R5 | `get` with a 251-byte key | `CLIENT_ERROR bad command line format` | `MemcachedServerSpecCaseTests.R5_KeyOf251Bytes_IsAnsweredAloneByABadCommandLine` |
| R6 | `set greeting 0 0 5` `helloXX` | `CLIENT_ERROR bad data chunk` | `MemcachedServerSpecCaseTests.R6_DataNotEndedByCrLf_IsABadDataChunkAndNothingIsStored` |
| R7 | `GET greeting`, then M2 | `ERROR`, M2's reply | `MemcachedServerSpecCaseTests.R7_UpperCaseName_IsAnErrorAndTheNextCommandIsAnswered` |
| R8 | M1 one byte at a time | as M1 | `MemcachedServerSpecCaseTests.R8_M1OneByteAtATime_IsStored` |
| R9 | `set` with a 251-byte key, and `hello` | `CLIENT_ERROR bad command line format`, `ERROR` | `MemcachedServerSpecCaseTests.R9_DataOfARefusedStorageLine_IsReadAsALine` |
| R10 | `get visits` after M10 and M11 | `0` and a space | `MemcachedServerSpecCaseTests.R10_ShorterNumberAfterDecr_IsReadPaddedWithASpace` |
| R11 | before login, `add k 0 0 5` `hello` | `CLIENT_ERROR unauthenticated` twice | `MemcachedServerSpecCaseTests.R11_AddBeforeLogin_IsUnauthenticatedForTheLineAndForItsData` |
| R12 | before login, `set k 0 0 5` `hello` | `CLIENT_ERROR bad authentication token format` | `MemcachedServerSpecCaseTests.R12_OneWordLoginData_IsABadAuthenticationToken` |
| R13 | `replace`, then `set`, of 1048577 bytes to a stored key | `SERVER_ERROR object too large for cache`; the old value stays, then goes | `MemcachedServerSpecCaseTests.R13_ValueOf1048577Bytes_KeepsTheOldValueAfterReplaceAndRemovesItAfterSet` |
| R14 | with an account and anonymous use, L1's login, with `--allow-plaintext-auth` or TLS | `STORED`, and no item `auth` | `MemcachedServerSpecCaseTests.R14_LoginUnderAuthWhereNoneIsNeeded_IsStoredNowhere` |
| R15 | R14 over `memcached://` without `--allow-plaintext-auth` | `CLIENT_ERROR authentication failure`, and no item `auth` | `MemcachedServerSpecCaseTests.R15_RightPasswordInClearTextWhereNoneIsNeeded_IsRefusedAndStoredNowhere` |
| R16 | `set` of 1048576 bytes, then `append` of 1 byte | `STORED`, `NOT_STORED`, the value unchanged | `MemcachedServerSpecCaseTests.R16_AppendPastOneMebibyte_IsNotStoredAndTheValueStays` |
| R17 | before login, `set auth 0 0 18` `alice s3cret extra` | `STORED` | `MemcachedServerSpecCaseTests.R17_LoginWithMoreThanTwoWords_UsesTheFirstTwo` |
| R18 | before login, a login block not ended by CR LF | `CLIENT_ERROR bad command line termination` | `MemcachedServerSpecCaseTests.R18_LoginBlockNotEndedByCrLf_IsABadCommandLineTermination` |
| R19 | `POST / HTTP/1.1` where no login is needed | no reply, the connection closes | `MemcachedServerSpecCaseTests.R19_HttpRequestLineWhereNoLoginIsNeeded_ClosesWithNoReply` |
| R20 | `touch greeting 4294967296`, then `touch greeting 2147483648`, with a `get` after each | `TOUCHED` each time; the key is there, then gone | `MemcachedServerSpecCaseTests.R20_ExptimePast32Bits_CountsItsLow32BitsAsASignedNumber` |
| R21 | `touch greeting 9223372036854775808` | `CLIENT_ERROR invalid exptime argument` | `MemcachedServerSpecCaseTests.R21_ExptimePast64Bits_IsAnInvalidExptimeArgument` |
| R22 | `set greeting 0 0 5` `helloXX` and its line ending | `CLIENT_ERROR bad data chunk`, `ERROR` | `MemcachedServerSpecCaseTests.R22_LineEndingLeftAfterABadDataChunk_IsAnEmptyLineAndAnError` |

## The server

"D2" is decision 2 of ADR-0234, and so on.

| ID | Requirement | Covered by |
| --- | --- | --- |
| Memcached:D2-1 | Lines, words, word counts, numbers and `ERROR`; an `HTTP/` line closes. | `MemcachedCommandLineTests`, `MemcachedServerTests.Command_IsAnswered` |
| Memcached:A2-1 | An `exptime` or a delay of up to 64 bits counts by its low 32, and `flags` likewise, a negative one as `safe_strtoul` reads it; past 64 bits the line is refused. | `MemcachedServerTests.SetWithAnExptimeOfUpTo64Bits_ExpiresByItsLow32Bits`, `MemcachedServerTests.GatWithAnExptimeOfUpTo64Bits_AnswersTheValueAndExpiresItByItsLow32Bits`, `MemcachedServerTests.FlushAllWithADelayWhoseLow32BitsAreNotPositive_FlushesAtOnce`, `MemcachedServerTests.FlushAllWithADelayPast32Bits_FlushesAfterTheSecondsOfItsLow32Bits`, `MemcachedServerTests.ExptimePast64Bits_IsRefusedAndARefusedSetLeavesItsDataAsACommand`, `MemcachedServerTests.FlagsOfUpTo64Bits_AreReadBackAsTheirLow32Bits`, `MemcachedServerTests.FlagsMemcachedRefuses_AreABadCommandLineAndTheDataIsReadAsACommand` |
| Memcached:D2-2 | `noreply` silences every reply of a command that takes it, refusals included, and nothing before login. | `MemcachedServerTests.NoReply_SilencesEveryReplyOfItsCommand`, `MemcachedServerTests.LoginWithNoReply_IsAnsweredAllTheSame` |
| Memcached:D2-3 | A line past its bound closes with no bytes. | `MemcachedCommandReaderTests.ReadLineAsync_LineWithNoEndPastMaxLine_IsTooLong`, `MemcachedServerTests.LineWithNoEndPastMaxLine_ClosesWithNoBytes` |
| Memcached:D3-1 | Every command of the spec, `cas` numbers, `append`, `prepend`, `incr`, `decr` and expiry. | `MemcachedItemsTests` |
| Memcached:D3-2 | A value past its limit, `--max-filesize` included, is read and dropped without being held. | `MemcachedItemsTests.MaxValueByteCount_IsTheSmallerOfOneMebibyteAndANonZeroMaxFilesize`, `MemcachedCommandReaderTests.DiscardDataBlockAsync_OversizedBlock_DropsItAndItsTwoBytesUnchecked` |
| Memcached:D3-3 | 64 MiB and 1000000 items, expired items holding no room, and the replies at a bound. | `MemcachedItemsTests.Set_PastSixtyFourMebibytesOfKeysAndValues_IsOutOfMemory`, `MemcachedItemsTests.Set_PastAMillionItems_IsOutOfMemory`, `MemcachedItemsTests.Store_WhenOnlyExpiredItemsHoldTheRoom_RemovesThemAndStores`, `MemcachedServerTests.ValuePastTheBoundOnBytesHeld_IsOutOfMemory`, `MemcachedServerTests.IncrToALongerNumberWhenTheCacheIsFull_IsOutOfMemoryAndTheNumberStays` |
| Memcached:D3-4 | `flush_all` with and without a delay. | `MemcachedItemsTests.FlushAll_WithNoPositiveDelay_RemovesEveryItemNow`, `MemcachedItemsTests.FlushAll_WithADelay_RemovesAtThatInstantWhatWasStoredBeforeIt` |
| Memcached:D4-1 | A retrieval refuses a long key before writing, and streams its blocks. | `MemcachedServerSpecCaseTests.R5_KeyOf251Bytes_IsAnsweredAloneByABadCommandLine`; one block is written at a time by `MemcachedCommandAnswers` (no test sees the writes apart) |
| Memcached:D5-1 | Login before use; the plain-text rule; a right login under `auth` is stored nowhere. | `MemcachedServerTests.RightPasswordInClearTextWhereALoginIsNeeded_IsRefused`, `MemcachedServerTests.SetThatIsNoRightLoginUnderAuth_IsAnOrdinaryOne`, `MemcachedServerSpecCaseTests.R15_RightPasswordInClearTextWhereNoneIsNeeded_IsRefusedAndStoredNowhere` |
| Memcached:D6-1 | No password reaches the log, however the bytes are split; the event stream keeps the bytes as they crossed the connection (ADR-0182 decision 4). | `MemcachedPasswordRedactionTests`, `MemcachedClientsMeetSurlTests.Libmemcached_LogsInAndUsesTheCache` |
| Memcached:D7-1 | `version`, `verbosity`, `quit`, and `stats` and its arguments. | `MemcachedServerTests.Command_IsAnswered`, `MemcachedServerTests.Stats_GivesEveryLineInOrder`, `MemcachedServerTests.StatsReset_ZeroesTheRunningTotals`, `MemcachedServerTests.StatsWithAnArgument_AnswersAnEmptyReportOrAnError` |
| Memcached:D8-1 | One `memcached` store change for each item changed, naming its exchange, and none when nothing changes. | `MemcachedServerEventTests`, `MemcachedItemsEventTests` |
| Memcached:D9-1 | `delay`, `drop`, `error`, `out-of-space` and `refuse-login`. | `MemcachedServerFaultTests`; `refuse-login` acts in the policy, whose refusal is `MemcachedServerSpecCaseTests.L2_WrongPassword_IsAnAuthenticationFailureAndTheConnectionMayTryAgain` |
| Memcached:D10-1 | Head and idle timeouts, and `ERROR Too many open connections`. | `MemcachedServerTests.NoCompleteFirstCommandWithinTheHeadTimeout_ClosesWithNoBytes`, `MemcachedServerTests.LaterCommand_HasTheHeadTimeoutFromItsFirstByte`, `MemcachedServerTests.IdleTimeout_EndsTheWaitForTheNextCommandWithNoMoreBytes`, `MemcachedServerTests.RefusedConnection_IsToldThereAreTooManyAndClosed` |
| Memcached:D11-1 | Seeds, reads, listings, reset to the kept seeds, snapshot and restore in the library. | `MemcachedItemsStandInTests`, `MemcachedGlobPatternTests` |
| Memcached:D1-1 | `memcached` and `memcacheds` from `surl`, `Surl.Api` and `surl-mcp`: port 11211, exit 58 without a certificate, off under `SURL_EXTENSIONS=0`, reset and snapshot with the other stores. | `MemcachedCompositionTests`, `SurlServerTests.StartAsync_MemcachedAndMemcacheds_AnItemStoredOverEachIsReadBackOverTheOther`, `SurlServerTests.ResetAndRestoreAsync_MemcachedItemsBesideRedisKeys_EachStoreKeepsItsOwn`, `MemcachedMcpTests` |
| Memcached:D11-2 | `set_item`, `read_item`, `list_items`, `SurlServer.MemcachedItems` and the start-time seeds, reached from `Surl.Api`, `surl-mcp` and the control endpoint. | `SurlServerTests.MemcachedItems_SeededChangedOverMemcachedAndReadBack_ShowsFlagsAndExpiry`, `SurlServerTests.MemcachedItems_ListAsync_PagesMatchingKeysInByteOrder`, `SurlServerTests.StartAsync_MemcachedItems_AreHeldFromTheStartAndReturnedByAResetWithExpiryMeasuredAgain`, `MemcachedItemsMcpTests.StartServer_MemcachedItems_AreReadOverMemcachedAndChangesAreReadBackByTheStoreOperations`, `SurlServerTests.ControlEndpoint_MemcachedItems_AreSeededChangedOverMemcachedAndReadBack` |
| Memcached:D13-1 | libmemcached and `Cache::Memcached::Fast` work against Surl, with a login, over TCP and through TLS. | `MemcachedClientsMeetSurlTests.Libmemcached_LogsInAndUsesTheCache`, `MemcachedClientsMeetSurlTests.CacheMemcachedFast_LogsInAndUsesTheCache`, `MemcachedClientsMeetSurlTests.Libmemcached_WithAWrongPassword_IsRefused`, `MemcachedClientsMeetSurlTests.CacheMemcachedFast_WithAWrongPassword_IsRefused`, each over TCP and through `stunnel4` over TLS; `Integration`, Linux |
| Memcached:meta | The meta commands. | n/a: not in the spec's version 1; answered `ERROR` (`MemcachedServerTests.Command_IsAnswered`) |
| Memcached:binary | The binary protocol and SASL. | n/a: not in the spec's version 1 |
| Memcached:udp | UDP. | n/a: not in the spec's version 1 |
| Memcached:evict | Removing old items to make room, and management commands. | n/a: not in the spec's version 1 |
| Memcached:C1-C6 | The spec's cases C1 to C6. | n/a: they are the client's alone |
