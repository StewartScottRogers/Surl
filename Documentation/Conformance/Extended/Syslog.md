# Syslog requirement matrix

The server-side requirements `Surl.Extended.Protocol.Syslog` is to answer, for the `syslog`
and `syslogs` schemes. Written from the shared specification
[Syslog.md version 2](https://github.com/StewartScottRogers/Surly/blob/d21a8c453/Documentation/Planning/Protocols-In-Work/Syslog.md),
RFC 3164, 5424, 5425, 5426 and 6587, as
[ADR-0232](../../Planning/Decisions/ADR-0232-how-the-syslog-collector-receives-syslog-and-syslogs.md)
decides, never from the Curl port. "Covered by" names the tests that prove each row.
`n/a: reason` says why a row needs no test.

## The specification's cases

| Case | Received | Result | Covered by |
| --- | --- | --- | --- |
| S1 | `<13>1 2026-12-25T10:00:00Z web1 curl - - - hello` (48 bytes) | `syslog/user/notice` | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived` |
| S2 | `<131>1 2026-12-25T10:00:00Z web1 backup 42 DISK - disk full` (59) | `syslog/local0/error` | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived`, `SurlServerTests.StartAsync_SyslogAndSyslogs_S2SentOverUdpTcpAndTlsReachesAnMqtt5SubscriberAndTheTopicLog` |
| S3 | `<13>1 2026-12-25T10:00:00Z web1 curl - - [order@32473 id="7" note="a\]b"] shipped` (81) | `syslog/user/notice` | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived` |
| S4 | S1 with `café` in UTF-8 for `hello` (48) | kept byte for byte | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived` |
| S5 | two messages ending `one` and `two` (46 each), framed `46 ...46 ...` | both, in order | `SyslogConnectionProtocolServerTests.ServeAsync_S5_PublishesBothInOrder`, `SyslogDatagramProtocolServerTests.ServeAsync_S5InTwoDatagrams_PublishesBothInOrderInOneExchange` |
| S6 | `<13>1 2026-12-25T10:00:00Z web1 curl - - -` (42) | `syslog/user/notice` | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived` |
| R1 | `<34>Oct 11 22:14:15 mymachine su: 'su root' failed for lonvick on /dev/pts/8` | BSD, `syslog/auth/crit` | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived` |
| R2 | S1 over TCP ended by a line feed, no length | as S1 | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming` |
| R3 | UDP datagram `hello` | `syslog/malformed`, keeps serving | `SyslogDatagramProtocolServerTests.ServeAsync_R3ThenS1_KeepsServingAndMarksTheMalformedOne` |
| R4 | `<192>1 - - - - - -` | `syslog/malformed` | `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_SpecificationCaseInADatagram_PublishesItAsReceived` |
| R5 | S1 over TCP one byte at a time | as S1 | `SyslogConnectionProtocolServerTests.ServeAsync_R5_S1OneByteAtATimeUnderAHeadTimeout_PublishesIt` |
| R6 | over one TCP connection: `hello` and a line feed, then S1 with its length | `hello` to `syslog/malformed`, then as S1 | `SyslogConnectionProtocolServerTests.ServeAsync_R6_HelloEndedByALineFeedThenCountedS1_PublishesMalformedThenS1` |
| R7 | as R6 with `048 hello`, and again with `12x`, for `hello` | the frame to `syslog/malformed`, then as S1 | `SyslogConnectionProtocolServerTests.ServeAsync_R7_AnUnreadableLengthThenCountedS1_PublishesMalformedThenS1` |
| R8 | `48 <13>1` over TCP, then the sender closes | `<13>1` to `syslog/malformed` | `SyslogConnectionProtocolServerTests.ServeAsync_R8_ACountedFrameTheSenderCutsOff_PublishesTheBytesReceivedAsMalformed` |
| R9 | `<99>1 - - - - - -` | `syslog/12/error` | `SyslogConnectionProtocolServerTests.ServeAsync_R9_FacilityTwelve_PublishesUnderItsNumber`, `SyslogDatagramProtocolServerTests.ServeAsync_R9_ADatagramWithFacilityTwelve_PublishesUnderItsNumber` |

## Reading a message

| ID | Requirement | Covered by |
| --- | --- | --- |
| Syslog:RFC5424-6.2.1-1 | PRI is 0 to 191 with no leading zero; facility is the value divided by 8, severity the remainder. | `SyslogMessageReaderTests.Read_Priority_NamesTheTopic`, `SyslogMessageReaderTests.Read_NoValidPriority_IsMalformedAndKeepsTheBytes` |
| Syslog:RFC5424-6-1 | After `<n>1 ` the header fields have RFC 5424's syntax and lengths, `-` allowed; anything else is malformed with a reason. | `SyslogMessageReaderTests.Read_Rfc5424BrokenHeaderOrStructuredData_IsMalformedWithTheReason`, `SyslogMessageReaderTests.Read_Rfc5424HeaderField_IsAcceptedAtItsLongestAndRefusedPastIt`, `SyslogMessageReaderTests.Read_EveryNilHeaderField_IsAbsent` |
| Syslog:RFC5424-6.3-1 | Structured data is read with `\"`, `\\` and `\]`; another backslash is kept; a repeated `SD-ID` is malformed. | `SyslogMessageReaderTests.Read_Rfc5424StructuredData_IsKeptAsSent`, `SyslogMessageReaderTests.Read_Rfc5424BrokenHeaderOrStructuredData_IsMalformedWithTheReason` |
| Syslog:RFC5424-6.4-1 | `MSG` bytes are kept unchanged, BOM included, UTF-8 or not. | `SyslogMessageReaderTests.Read_Rfc5424MessageWithBomAndBytesThatAreNotUtf8_KeepsThem` |
| Syslog:RFC5424-6.1-1 | A message of 2048 bytes is accepted on every transport. | `SyslogMessageReaderTests.Read_Rfc5424MessageOf2048Bytes_IsAccepted` |
| Syslog:RFC3164-4.1-1 | Any other valid PRI is BSD format; time, host and tag are read where they match and are absent otherwise. | `SyslogMessageReaderTests.Read_BsdHeader_GivesTimeHostAndTag`, `SyslogMessageReaderTests.Read_OtherPriorityWithoutABsdHeader_IsBsdTextWithNoFields` |
| Syslog:ADR0232-6-1 | No input makes the reader throw. | `SyslogMessageReaderTests.Read_EveryPrefixOfEveryCase_NeverThrowsAndKeepsTheBytes`, `SyslogMessageReaderTests.Read_RandomBytes_NeverThrows` |

## Carriers and framing

| ID | Requirement | Covered by |
| --- | --- | --- |
| Syslog:RFC5426-3.1-1 | One datagram is one message; an empty one is malformed. | `SyslogDatagramProtocolServerTests.ServeAsync_S5InTwoDatagrams_PublishesBothInOrderInOneExchange`, `SyslogDatagramProtocolServerTests.ServeAsync_R3ThenS1_KeepsServingAndMarksTheMalformedOne` |
| Syslog:RFC5426-3.2-1 | A datagram up to 65507 bytes is read whole, whatever `--max-message` is. | `SyslogDatagramProtocolServerTests.ServeAsync_ADatagramOf65507Bytes_IsPublishedWholeWhateverMaxMessageIs` |
| Syslog:RFC5426-3.3-1 | `syslog` listens on 514 by default, UDP and TCP on one port. | `SyslogTransportOptionTests`, `SyslogCompositionTests.ExpandSyslogListenUrls_EachTransportList_LeavesTheSyslogListenUrlOnlyThoseCarriers` and `ComposeAsync_EachTransportChoice_StartsThoseListeners` |
| Syslog:RFC5425-4.1-1 | `syslogs` listens on 6514 by default, TLS from the first byte. | `SyslogTransportOptionTests`, `SyslogCompositionTests.ComposeAsync_EachTransportChoice_StartsThoseListeners` |
| Syslog:RFC6587-3.4.1-1 | A frame starting `1` to `9` is counted; TCP and TLS alike. | `SyslogFrameReaderTests.ReadAsync_S1FramedByLength_ReadsIt`, `SyslogFrameReaderTests.ReadAsync_S5BackToBack_ReadsBothInOrder` |
| Syslog:RFC6587-3.4.2-1 | A frame starting `<` ends at a line feed, a carriage return staying in it. | `SyslogFrameReaderTests.ReadAsync_S1EndedByALineFeed_ReadsIt`, `SyslogFrameReaderTests.ReadAsync_FramingChangesFromFrameToFrame_ReadsEach` |
| Syslog:RFC6587-3.4.3-1 | The framing may change from one frame to the next. | `SyslogFrameReaderTests.ReadAsync_FramingChangesFromFrameToFrame_ReadsEach` |
| Syslog:ADR0232-5-1 | A frame with no stated end (another first byte, or a count not followed by a space) is read to the next line feed or the end, published to `syslog/malformed`, the connection kept. | `SyslogFrameReaderTests.ReadAsync_FrameWithNoStatedEnd_IsReadToTheLineFeedAsMalformed`, `SyslogFrameReaderTests.ReadAsync_AfterAFrameWithNoStatedEnd_TheNextFrameIsRead` |
| Syslog:ADR0232-5-2 | A frame past `--max-message` closes the connection, is logged and is not published. | `SyslogFrameReaderTests.ReadAsync_FramePastTheLimit_IsTooLongAndEndsTheStream`, `SyslogConnectionProtocolServerTests.ServeAsync_FrameLongerThanMaxMessage_ClosesAndPublishesNothing` |
| Syslog:ADR0232-5-3 | A frame the sender cuts off is published to `syslog/malformed`; one Surl cuts off is not published. | `SyslogConnectionProtocolServerTests.ServeAsync_SenderEndsInsideAFrame_PublishesItAsMalformed`, `SyslogConnectionProtocolServerTests.ServeAsync_SurlCancelsInsideAFrame_LogsItAndPublishesNothing` |
| Syslog:RFC5425-4.4-1 | A sender's `close_notify` is answered with one. | `SurlServerTests.StartAsync_SyslogsSenderSendsCloseNotify_IsAnsweredWithCloseNotify` |
| Syslog:ADR0232-4-1 | No byte of syslog is sent to the sender on any carrier. | `PeerDisclosureTests`, and every `SyslogDatagramProtocolServerTests` case, whose flow throws on a send |
| Syslog:RFC6012 | DTLS. | n/a: not in the spec's version 2 |
| Syslog:RFC5848 | Signed messages. | n/a: not in the spec's version 2 |
| Syslog:Forwarding | Surl passing a message on to another collector. | n/a: not in the spec's version 2 |

## Publishing, access, limits and faults

| ID | Requirement | Covered by |
| --- | --- | --- |
| Syslog:ADR0232-7-1 | The topic is `syslog/<facility>/<severity>` or `syslog/malformed`; the payload is the message without framing; a malformed one carries the `syslog-malformed` header. | `SyslogMessageReaderTests.Read_Priority_NamesTheTopic`, `SyslogConnectionProtocolServerTests.ServeAsync_SpecificationCaseOnAConnection_PublishesItWithoutFraming`, `SyslogDatagramProtocolServerTests.ServeAsync_R3ThenS1_KeepsServingAndMarksTheMalformedOne` |
| Syslog:ADR0232-4-2 | Each publish is a bus `StoreChangedEvent` naming its exchange. | `SyslogDatagramProtocolServerTests.ServeAsync_S5InTwoDatagrams_PublishesBothInOrderInOneExchange` |
| Syslog:ADR0232-8-1 | With `-v`, one line per message carries its fields. | `SyslogConnectionProtocolServerTests.ServeAsync_AMessage_NotesItsFields` |
| Syslog:ADR0232-3-1 | `syslog` without `--allow-anonymous`, and `syslogs` without it or `--cacert`, are refused with exit 2; `syslogs` without a certificate with 58. | `SyslogCompositionTests.ComposeAsync_ASyslogListenUrlNobodyMaySendTo_IsRefusedFailedInitNamingTheOption`, `ComposeAsync_SyslogsWithoutACertificate_IsRefusedCertificateProblemFirst`, `ComposeAsync_SyslogsWithACaCertificateAndNoAllowAnonymous_Starts` |
| Syslog:ADR0232-9-1 | `--head-timeout`, `--idle-timeout` and `--max-message` act as ADR-0232 decision 9 says. | `SyslogConnectionProtocolServerTests.ServeAsync_FirstFrameNotCompleteWithinTheHeadTimeout_ClosesAndPublishesNothing`, `SyslogConnectionProtocolServerTests.ServeAsync_FrameLongerThanMaxMessage_ClosesAndPublishesNothing`, `SyslogCompositionTests.ServeAsync_IdleTimeoutSevenSeconds_EndsASilentTcpSenderAndASilentUdpFlowAndKeepsTheirMessages` |
| Syslog:ADR0232-9-2 | `delay` and `drop` apply at `accept` and `command`; `out-of-space` through the bus. | `SyslogConnectionProtocolServerTests.ServeAsync_DropRule_AbortsTheConnectionAndPublishesNeitherThatFrameNorTheNext`, `SyslogConnectionProtocolServerTests.ServeAsync_DelayRule_PublishesAfterTheHold`, `SyslogConnectionProtocolServerTests.ServeAsync_BusStoreFull_LogsAndKeepsServing` |
| Syslog:ADR0232-9-3 | `error` and `refuse-login` are refused at start. | `SyslogTransportOptionTests.Parse_AFaultKindSyslogNeverApplies_IsRefusedWithItsReason` |
| Syslog:ADR0232-11-1 | `logger` over UDP and TCP, and rsyslog over TLS, deliver messages on Linux. | `SyslogClientsSendToSurlTests.Logger_SendsToSyslog_TheMessageIsOnTheBus`, `SyslogClientsSendToSurlTests.Rsyslogd_ForwardsOverTlsToAnAnonymousSyslogs_TheMessageIsOnTheBus`, `SyslogClientsSendToSurlTests.Rsyslogd_ForwardsOverTlsWithAClientCertificateSurlVerifies_TheMessageIsOnTheBus` |
| Syslog:ADR0232-10-1 | From `Surl.Api` on port 0, a message is read from the control endpoint's topic log and by an `mqtt5` subscriber. | `SurlServerTests.StartAsync_SyslogAndSyslogs_S2SentOverUdpTcpAndTlsReachesAnMqtt5SubscriberAndTheTopicLog` |
