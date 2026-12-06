# DnsQuery requirement matrix

The server-side requirements `Surl.Extended.Protocol.DnsQuery` answers, for the `dns` scheme
(ADR-0083 decision 9). Written from the specifications
[ADR-0092](../../Planning/Decisions/ADR-0092-how-the-dns-server-answers-dns-and-its-encrypted-transports.md)
cites, never from the Curl port's client matrix. Each row binds a server; "Covered by" names the
test or tests that prove it; a row no test proves says UNCOVERED and names the task that will
cover it.

## Messages, records and names (RFC 1035, RFC 3596, RFC 2782, RFC 8659, RFC 3597)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC1035-4.1.1-1 | MUST | A response carries the query's ID, QR = 1 and the query's opcode, and copies RD. | `DnsQueryAnswererTests.Answer_Query_EchoesTheIdOpcodeRdAndQuestionWithQrSetAndRaClear`, `DnsAuthoritativeAnswerTests.ToResponse_QueryWithFlagsSet_CopiesIdOpcodeAndRdAndClearsTheRest` |
| DnsQuery:RFC1035-4.1.1-2 | MUST | AA is set in a response from a zone the server is authoritative for, and only then. | `DnsAuthoritativeLookupTests.Answer_MixedCaseQuestion_AnswersWithTheQuestionsOwnCase`, `DnsAuthoritativeLookupTests.Answer_NameBelowADelegation_AnswersAReferralWithGlue`, `DnsAuthoritativeLookupTests.Answer_NameOutsideEveryZone_AnswersRefusedWithRecursionUnavailable`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC1035-4.1.1-3 | MUST | RA says whether recursion is available; this server offers none, so RA = 0. | `DnsQueryAnswererTests.Answer_Query_EchoesTheIdOpcodeRdAndQuestionWithQrSetAndRaClear`, `DnsAuthoritativeLookupTests.Answer_NameOutsideEveryZone_AnswersRefusedWithRecursionUnavailable` |
| DnsQuery:RFC1035-4.1.1-4 | MUST | A query that cannot be interpreted is answered RCODE 1, Format error. | `DnsQueryAnswererTests.Answer_HeaderReadableQuestionNot_IsFormatErrorWithNoQuestion`, `DnsQueryAnswererTests.Answer_QuestionReadableRestNot_IsFormatErrorWithTheQuestionEchoed`, `DnsUdpProtocolServerTests.ServeAsync_UnreadableMessageWithAHeader_AnswersFormatError` |
| DnsQuery:RFC1035-4.1.1-5 | MUST | A kind of query the server does not support (an opcode other than QUERY) is answered RCODE 4, Not Implemented. | `DnsQueryAnswererTests.Answer_StatusOpcode_IsNotImplementedWithTheQuestionEchoed`, `DnsUdpProtocolServerTests.ServeAsync_StatusOpcode_AnswersNotImplementedWithTheQuestion` |
| DnsQuery:RFC1035-4.1.1-6 | MUST | A query the server will not answer for policy reasons is answered RCODE 5, Refused. | `DnsAuthoritativeLookupTests.Answer_NameOutsideEveryZone_AnswersRefusedWithRecursionUnavailable`, `DnsAuthoritativeLookupTests.Answer_NoZoneAtAll_AnswersRefused`, `DnsAuthoritativeLookupTests.Answer_ClassOtherThanInternet_AnswersRefused` |
| DnsQuery:RFC9619-1 | MUST | A QUERY whose QDCOUNT is not 1 is answered FORMERR. | `DnsQueryAnswererTests.Answer_TwoQuestions_IsFormatErrorWithNoQuestion`, `DnsQueryAnswererTests.Answer_NoQuestion_IsFormatErrorWithNoQuestion`, `DnsUdpProtocolServerTests.ServeAsync_TwoQuestions_AnswersFormatError` |
| DnsQuery:RFC1035-4.1.2-1 | MUST | The response echoes the question section. | `DnsQueryAnswererTests.Answer_Query_EchoesTheIdOpcodeRdAndQuestionWithQrSetAndRaClear`, `DnsUdpProtocolServerTests.ServeAsync_Query_AnswersWithItsIdAndQuestionEchoed` |
| DnsQuery:RFC1035-4.1.4-1 | MAY | Names in a response are compressed with pointers to earlier occurrences. | `DnsMessageWriterTests.Write_Rfc1035CompressionExample_WritesTheRfcsPointers`, `DnsMessageWriterTests.WriteThenRead_NameResponse_KeepsTheNameCompressed` |
| DnsQuery:RFC1035-4.1.4-2 | MUST | A compressed name in a received message is read; a pointer that loops or leaves the message is refused. | `DnsMessageReaderTests.Read_Rfc1035CompressionExample_ReadsTheThreeNames`, `DnsMessageReaderTests.Read_PointerToItself_IsRefusedAsNotBackwards`, `DnsMessageReaderTests.Read_PointerLoopBetweenTwoNames_IsRefusedAsNotBackwards`, `DnsMessageReaderTests.Read_PointerPastTheMessageEnd_IsRefused` |
| DnsQuery:RFC1035-2.3.4-1 | MUST | A label is at most 63 octets and a name at most 255 octets. | `DnsNameTests.Constructor_LabelOf64Bytes_Throws`, `DnsNameTests.Constructor_LabelOf63Bytes_IsAccepted`, `DnsNameTests.Constructor_NameOf256Bytes_Throws`, `DnsNameTests.Constructor_NameOf255Bytes_IsAccepted` |
| DnsQuery:RFC1035-3.4.1-1 | MUST | An A record's RDATA is a 32-bit address. | `DnsMessageWriterTests.WriteThenRead_AResponse_KeepsTheAddressInFourBytes`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC3596-2.2-1 | MUST | An AAAA record's RDATA is a 128-bit address. | `DnsMessageWriterTests.WriteThenRead_AaaaResponse_KeepsTheAddressInSixteenBytes`; live: `CurlPortClientQueriesSurlOverDnsTests.Aaaa_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC1035-3.3-1 | MUST | NS, CNAME, PTR, MX, TXT and SOA RDATA are written in their section 3.3 forms. | `DnsMessageWriterTests.WriteThenRead_NameResponse_KeepsTheNameCompressed`, `DnsMessageWriterTests.WriteThenRead_SoaResponse_KeepsEveryField`, `DnsMessageWriterTests.WriteThenRead_MxResponse_KeepsPreferenceAndExchange`, `DnsMessageWriterTests.WriteThenRead_TxtResponse_KeepsEveryStringInOrder`; live: `CurlPortClientQueriesSurlOverDnsTests.Mx_IsAnsweredWithTheZonesExchangeAndItsAddress` |
| DnsQuery:RFC2782-1 | MUST NOT | An SRV record's Target is not compressed. | `DnsMessageWriterTests.WriteThenRead_SrvResponse_KeepsEveryFieldAndWritesTheTargetInFull` |
| DnsQuery:RFC8659-4.1-1 | MUST | A CAA record's RDATA is the Flags octet, the Tag length and Tag, then the Value. | `DnsMessageWriterTests.WriteThenRead_CaaResponse_KeepsFlagsTagAndValueInRfc8659Form` |
| DnsQuery:RFC3597-4-1 | MUST NOT | Names inside the RDATA of a type later than RFC 1035's, or unknown, are not compressed. | `DnsMessageWriterTests.WriteThenRead_SrvResponse_KeepsEveryFieldAndWritesTheTargetInFull`, `DnsMessageWriterTests.Write_SuffixWrittenUncompressedInSrv_IsPointedToByALaterName`; SRV is the one served post-RFC 1035 type with a name in its RDATA |
| DnsQuery:RFC3597-5-1 | MUST | A record of a type the server does not know is served from its `\#` presentation form, its RDATA as given. | `DnsMessageWriterTests.WriteThenRead_UnknownTypeResponse_KeepsTheRdataOpaque`, `DnsZoneSetTests.Add_GenericFormForEveryLength_ReadsOpaqueAndEmptyData` |
| DnsQuery:RFC4343-4.1-1 | MUST | Names are compared without regard to ASCII case, and the question's case is kept in the response. | `DnsAuthoritativeLookupTests.Answer_MixedCaseQuestion_AnswersWithTheQuestionsOwnCase` |

## The authoritative answer (RFC 1034, RFC 1035 section 5, RFC 2181, RFC 2308, RFC 4592, RFC 6604)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC1035-5.1-1 | MUST | A master file's `$ORIGIN`, `$TTL`, `@`, relative names, blank owners, parentheses, comments and escapes are read. | `DnsZoneSetTests.Add_CrlfLinesOriginTabsAndClassBeforeTtl_ReadsEachRecordIntoItsSet`, `DnsZoneSetTests.Add_NamesWithEscapesAndRoot_ReadsEachLabelByte`, `DnsZoneSetTests.Add_ZoneFileWithEveryServedType_LoadsTheZoneAtItsFileName` |
| DnsQuery:RFC1035-5.2-1 | MUST | A zone has exactly one SOA, at its top. | `DnsZoneSetTests.Add_NoSoa_RefusesTheZoneWithoutALine`, `DnsZoneSetTests.Add_MalformedLine_RefusesTheZoneNamingTheLine (a second SOA, an SOA below the apex)` |
| DnsQuery:RFC2181-10.1-1 | MUST NOT | A name with a CNAME holds no other data; such a zone is refused. | `DnsZoneSetTests.Add_MalformedLine_RefusesTheZoneNamingTheLine (a CNAME beside other data)` |
| DnsQuery:RFC2181-5.2-1 | MUST | The records of one RRset share one TTL; a zone where they do not is refused. | `DnsZoneSetTests.Add_MalformedLine_RefusesTheZoneNamingTheLine (records of one set with different TTLs)` |
| DnsQuery:RFC2181-5.1-1 | MUST | An RRset is sent whole or not at all. | `DnsUdpResponseWriterTests.Write_AnswersPastTheLimit_KeepsWholeRecordSetsAndTheOpt`, `DnsUdpProtocolServerTests.ServeAsync_AnswerOver512Bytes_SetsTcAndSendsOnlyTheRecordSetsThatFit` |
| DnsQuery:RFC1034-4.3.2-1 | MUST | A name and type that exist are answered with the RRset. | `DnsAuthoritativeLookupTests.Answer_NameAndTypeExist_AnswersTheSetWithTheApexNsAndAddressesOfTargets`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC1034-4.3.2-2 | MUST | A CNAME met before the type asked for is put in the answer and the lookup continues at its target. | `DnsAuthoritativeLookupTests.Answer_InZoneCanonicalName_FollowsItToTheARecord`, `DnsAuthoritativeLookupTests.Answer_ChainIntoAnotherZone_AnswersFromThatZone` |
| DnsQuery:RFC1034-4.3.2-3 | MUST | A name at or below a delegation is answered with the delegation's NS RRset in authority, its glue in additional, and AA = 0. | `DnsAuthoritativeLookupTests.Answer_NameBelowADelegation_AnswersAReferralWithGlue`, `DnsAuthoritativeLookupTests.Answer_NameAtADelegation_AnswersAReferralWithGlue` |
| DnsQuery:RFC1034-3.6.2-1 | MUST | A CNAME chain that loops is not followed forever. | `DnsAuthoritativeLookupTests.Answer_ChainThatLoops_AnswersServerFailure`, `DnsAuthoritativeLookupTests.Answer_ChainPastSixteen_AnswersServerFailureWithSixteen` |
| DnsQuery:RFC6604-2-1 | MUST | After a CNAME chain the RCODE is the last name's. | `DnsAuthoritativeLookupTests.Answer_ChainToAMissingName_AnswersTheChainWithNxDomain` |
| DnsQuery:RFC2308-2.1-1 | MUST | A name that does not exist is answered NXDOMAIN. | `DnsAuthoritativeLookupTests.Answer_MissingName_AnswersNxDomainWithTheSoa`; live: `CurlPortClientQueriesSurlOverDnsTests.MissingName_IsNxdomainWithTheZonesSoa` |
| DnsQuery:RFC2308-3-1 | MUST | A negative answer (NXDOMAIN or NODATA) carries the zone's SOA in the authority section. | `DnsAuthoritativeLookupTests.Answer_MissingName_AnswersNxDomainWithTheSoa`, `DnsAuthoritativeLookupTests.Answer_NameWithoutTheType_AnswersNoDataWithTheSoaAtItsNegativeTtl`; live: `CurlPortClientQueriesSurlOverDnsTests.MissingName_IsNxdomainWithTheZonesSoa` |
| DnsQuery:RFC2308-3-2 | MUST | That SOA's TTL is the lower of its own TTL and its MINIMUM field. | `DnsAuthoritativeLookupTests.Answer_NameWithoutTheType_AnswersNoDataWithTheSoaAtItsNegativeTtl`, `DnsAuthoritativeLookupTests.Answer_MissingName_SoaTtlBelowMinimum_UsesTheSoaTtl`, `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484LongLabelGet_AnswersNxdomainWithTheSoasNegativeTtlAsMaxAge`; live: `CurlPortClientQueriesSurlOverDnsTests.MissingName_IsNxdomainWithTheZonesSoa` |
| DnsQuery:RFC4592-2.2.2-1 | MUST | An empty non-terminal exists: a query for it is NODATA, not NXDOMAIN. | `DnsAuthoritativeLookupTests.Answer_EmptyNonTerminal_AnswersNoData` |
| DnsQuery:RFC4592-3.3.1-1 | MUST | A wildcard answers a name below its parent only when no closer name exists, with the question's name as owner. | `DnsAuthoritativeLookupTests.Answer_NameBelowAWildcardsParent_AnswersTheWildcardAsTheName`, `DnsAuthoritativeLookupTests.Answer_WildcardsParentItself_AnswersNoDataNotTheWildcard`, `DnsAuthoritativeLookupTests.Answer_WildcardWithoutTheType_AnswersNoData` |
| DnsQuery:RFC4592-4.2-1 | SHOULD NOT | A wildcard NS is not served. | `DnsZoneSetTests.Add_MalformedLine_RefusesTheZoneNamingTheLine (the wildcard NS data row: refused at load)` |
| DnsQuery:RFC1035-3.3.9-1 | SHOULD | MX, NS and SRV targets' in-zone addresses go in the additional section. | `DnsAuthoritativeLookupTests.Answer_NameAndTypeExist_AnswersTheSetWithTheApexNsAndAddressesOfTargets`, `DnsAuthoritativeLookupTests.Answer_ServiceLocation_AddsTheTargetsAddress`; live: `CurlPortClientQueriesSurlOverDnsTests.Mx_IsAnsweredWithTheZonesExchangeAndItsAddress` |

## EDNS(0) (RFC 6891, RFC 3225, RFC 7830, RFC 8467)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC6891-6.1.1-1 | MUST | A query with more than one OPT record is answered FORMERR. | `DnsQueryAnswererTests.Answer_TwoOptRecords_IsFormatErrorWithNoOpt` |
| DnsQuery:RFC6891-6.1.2-1 | MUST | Unknown EDNS options are ignored. | `DnsQueryAnswererTests.Answer_UnknownEdnsOption_IsIgnoredAndNotEchoed` |
| DnsQuery:RFC6891-6.1.3-1 | MUST | A query with an EDNS version the server does not implement is answered BADVERS with the version it does. | `DnsQueryAnswererTests.Answer_OptVersionOne_IsBadVersWithAnOptOfVersionZero` |
| DnsQuery:RFC6891-6.2.5-1 | MUST | A requestor payload size below 512 is treated as 512. | `DnsUdpResponseWriterTests.LimitFor_PayloadSize_IsClampedFrom512To1232` |
| DnsQuery:RFC6891-7-1 | MUST | A response to a query with OPT carries an OPT; a response to a query without one carries none. | `DnsQueryAnswererTests.Answer_Query_EchoesTheIdOpcodeRdAndQuestionWithQrSetAndRaClear`, `DnsQueryAnswererTests.Answer_OptWithDnssecOk_AnswersWithTheServerPayloadSizeAndDoCopied` |
| DnsQuery:RFC3225-3-1 | MUST | The DO bit of the query is copied to the response. | `DnsQueryAnswererTests.Answer_OptWithDnssecOk_AnswersWithTheServerPayloadSizeAndDoCopied` |
| DnsQuery:RFC8467-4.1-1 | SHOULD | Over an encrypted transport, a response to a padded query is padded to a multiple of 468 octets. | `DnsOverHttpsHandlerTests.AnswerAsync_PostWhoseOptCarriesAnEmptyPaddingOption_AnswersAMultipleOf468WithOnePaddingOptionOfZeros`, `DnsOverQuicConnectionServerTests.ServeAsync_QueryWhoseOptCarriesPadding_IsAnsweredWithAPaddingOption`, `DnsResponseWriterTests.WritePaddedWithin_QueryWithPadding_AnswersAMultipleOf468WithTheOptLast`; DoT answers are not padded by this server, so the row is proved for DoH and DoQ only |
| DnsQuery:RFC8467-4-1 | SHOULD NOT | Cleartext UDP and TCP responses are not padded. | `DnsUdpProtocolServerTests.ServeAsync_QueryWhoseOptCarriesPadding_IsAnsweredUnpadded`, `DnsTcpProtocolServerTests.ServeAsync_QueryWhoseOptCarriesPadding_IsAnsweredUnpadded` |

## UDP (RFC 1035 section 4.2.1, RFC 2181 section 9)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC1035-4.2.1-1 | MUST | Without EDNS, a UDP response is at most 512 octets. | `DnsUdpResponseWriterTests.LimitFor_PayloadSize_IsClampedFrom512To1232`, `DnsUdpProtocolServerTests.ServeAsync_AnswerOver512Bytes_SetsTcAndSendsOnlyTheRecordSetsThatFit` |
| DnsQuery:RFC6891-6.2.3-1 | MUST | With EDNS, a UDP response is at most the requestor's payload size. | `DnsUdpResponseWriterTests.LimitFor_PayloadSize_IsClampedFrom512To1232`, `DnsUdpProtocolServerTests.ServeAsync_SameAnswerUnderAnOptPayloadSizeOf4096_SendsItWholeWithAnOpt` |
| DnsQuery:RFC2181-9-1 | MUST | TC is set only when required data does not fit; dropping additional records alone does not set it. | `DnsUdpResponseWriterTests.Write_AdditionalsPastTheLimit_DropsThemWithoutTc`, `DnsUdpResponseWriterTests.Write_ReferralAuthorityPastTheLimit_DropsItWithoutTc` |
| DnsQuery:RFC1035-4.2.1-2 | MUST | A UDP response goes to the address and port the query came from. | `DnsUdpProtocolServerTests.ServeAsync_Query_AnswersWithItsIdAndQuestionEchoed`, `DnsUdpProtocolServerTests.ServeAsync_LaterQueriesOnTheFlow_AreEachAnswered`; the answer is written to the flow the query arrived on |

## TCP (RFC 1035 section 4.2.2, RFC 7766)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC7766-5-1 | MUST | A server answering over UDP also answers over TCP. | `ExtendedProtocolServersTests.Compose_ThisBuild_RegistersDnsAsADatagramAndAConnectionServerSoOneListenUrlBindsUdpAndTcpOnOnePort`, `CommandLineRunnerExtendedProtocolTests.RunAsync_VerboseDnsWithTheSwitchUnset_BindsTcpThenUdpOnItsPortAndWritesOneStatusLineAndNoHttp3Note`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC1035-4.2.2-1 | MUST | Every message over TCP is preceded by its two-octet length. | `DnsTcpProtocolServerTests.ServeAsync_OneQuery_AnswersWithItsLengthPrefix` |
| DnsQuery:RFC7766-6.2.1-1 | MUST | Several queries are answered on one connection, which stays open after each answer. | `DnsTcpProtocolServerTests.ServeAsync_ThreePipelinedQueriesInOneRead_AnswersEachInOrderOnOneConnection` |
| DnsQuery:RFC7766-6.2.1.1-1 | SHOULD | Pipelined queries are read and answered without waiting for the client to read earlier answers. | `DnsTcpProtocolServerTests.ServeAsync_ThreePipelinedQueriesInOneRead_AnswersEachInOrderOnOneConnection`, `DnsTcpProtocolServerTests.ServeAsync_QuerySplitAcrossReads_IsAnsweredOnceWhole` |
| DnsQuery:RFC7766-6.2.3-1 | SHOULD | Idle connections are closed after a timeout. | `DnsTcpProtocolServerTests.ServeAsync_IdleConnectionCancelledForALimit_ClosesWithNoMoreBytes` |
| DnsQuery:RFC7766-8-1 | SHOULD | A response's length field and message are written together. | `DnsTcpProtocolServerTests.ServeAsync_OneQuery_AnswersWithItsLengthPrefix`, `DnsResponseWriterTests.WritePadded_FramesThePaddedMessage`; framing as one buffer is asserted; the test connection records bytes, not write calls |
| DnsQuery:RFC7766-6.2.1.1-2 | MAY | Pipelined answers are sent in any order. | n/a: ADR-0092 decision 4 answers in arrival order, which the RFC also allows |
| DnsQuery:RFC5936-2.2-1 | MUST | An AXFR answer starts and ends with the zone's SOA. | `DnsTcpProtocolServerTests.ServeAsync_ZoneTransferAllowed_SendsTheZoneBetweenTwoSoas`, `DnsTcpProtocolServerTests.ServeAsync_ZoneTransferPastOneFrame_SpansFramesWithTheQuestionInTheFirstOnly` |
| DnsQuery:RFC5936-4.2-1 | MUST NOT | AXFR is not served over UDP. | `DnsQueryAnswererTests.Answer_AxfrInADatagramWithZoneTransferAllowed_IsNotImplemented` |
| DnsQuery:RFC5936-2.2.1-1 | MAY | A server refuses a zone transfer by policy (REFUSED). | `DnsTcpProtocolServerTests.ServeAsync_ZoneTransferByDefault_IsRefusedWithTheQuestionEchoed`, `DnsQueryAnswererTests.Answer_ZoneTransfer_IsRefusedWithTheQuestionEchoed` |
| DnsQuery:RFC1995-4-1 | MAY | An IXFR the server cannot answer incrementally is answered with the whole zone; over UDP, with the SOA alone. | `DnsTcpProtocolServerTests.ServeAsync_ZoneTransferAllowed_SendsTheZoneBetweenTwoSoas (IXFR row)`, `DnsQueryAnswererTests.Answer_IxfrInADatagramWithZoneTransferAllowed_IsTheApexSoaAlone` |

## DNS over TLS (RFC 7858, RFC 8310, RFC 9103)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC7858-3.1-1 | MUST | DoT is served on TCP port 853 by default. | `DnsTransportCompositionTests.ExpandDnsListenUrls_TlsWithNoPort_Takes853` |
| DnsQuery:RFC7858-3.3-1 | MUST | Messages over TLS carry the two-octet length of RFC 1035 section 4.2.2. | `DnsTcpProtocolServerTests.ServeAsync_OneQuery_AnswersWithItsLengthPrefix`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC7858-3.4-1 | SHOULD | The TLS connection is kept for later queries and follows RFC 7766's idle guidance. | `DnsTcpProtocolServerTests.ServeAsync_ThreePipelinedQueriesInOneRead_AnswersEachInOrderOnOneConnection`, `DnsTcpProtocolServerTests.ServeAsync_IdleConnectionCancelledForALimit_ClosesWithNoMoreBytes`, `DnsTransportCompositionTests.ExpandDnsListenUrls_TlsOnAnExplicitPort_IsOneConnectionListenerThatIsTlsFromTheFirstByte` |
| DnsQuery:RFC9103-7.1-1 | MUST | A DoT server that agrees ALPN agrees `dot`. | `ServerTlsHandshakeDnsOverTlsTests.ForListener_DnsOverTls_OffersExactlyDot`, `ServerTlsHandshakeDnsOverTlsTests.UpgradeToTlsAsync_DnsOverTlsClient_AgreesDotOrNoProtocol` |
| DnsQuery:RFC8310-9-1 | MUST | TLS is at least version 1.2. | `TlsVersionRangeTests.Default_AcceptsTls12AndTls13`; the listener default range; no DoT-specific test pins the floor |

## DNS over HTTPS (RFC 8484)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC8484-4.1-1 | MUST | A server answers GET with the `dns` parameter, base64url-encoded without padding. | `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484ExampleGet_Answers200WithTheDnsMessageAndMaxAgeFromItsTtl`, `DnsOverHttpsHandlerTests.AnswerAsync_GetWithABadDnsParameter_Answers400`, `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484LongLabelGet_AnswersNxdomainWithTheSoasNegativeTtlAsMaxAge` |
| DnsQuery:RFC8484-4.1-2 | MUST | A server answers POST whose body is the query and whose `Content-Type` is `application/dns-message`. | `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484ExamplePost_Answers200WithTheDnsMessageAndMaxAgeFromItsTtl`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC8484-4.2-1 | MUST | A server implements the `application/dns-message` media type; a request of another type is not answered as DNS (415). | `DnsOverHttpsHandlerTests.AnswerAsync_PostOfAnotherMediaTypeOrNone_Answers415`, `DnsOverHttpsHandlerTests.AnswerAsync_PostWithTheMediaTypeInAnotherCaseOrWithAParameter_Answers200` |
| DnsQuery:RFC8484-4.2.1-1 | MUST | A DNS answer of any RCODE is sent with a 2xx status. | `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484LongLabelGet_AnswersNxdomainWithTheSoasNegativeTtlAsMaxAge` |
| DnsQuery:RFC8484-4.2.1-2 | MUST | A request that holds no DNS query is answered with an HTTP error status (400). | `DnsOverHttpsHandlerTests.AnswerAsync_PostWithNoBody_Answers400AsAnEmptyMessageIsDropped`, `DnsOverHttpsHandlerTests.AnswerAsync_GetWithABadDnsParameter_Answers400` |
| DnsQuery:RFC8484-5.1-1 | SHOULD | The response's freshness lifetime is no longer than the smallest TTL in the answer, or the negative TTL. | `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484ExampleGet_Answers200WithTheDnsMessageAndMaxAgeFromItsTtl`, `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484LongLabelGet_AnswersNxdomainWithTheSoasNegativeTtlAsMaxAge` |
| DnsQuery:RFC8484-5.2-1 | SHOULD | DoH is served over HTTP/2. | `DnsOverHttpsHandlerTests.Http2.ServeStreamAsync_Rfc8484ExampleGet_AnswersWithHeadersAndDataEndingTheStream`, `DnsConnectionRoutingProtocolServerTests.ServeAsync_DnsOverHttpsWithH2_ReadsThePrefaceAndAnswersWithSettings`, `TlsApplicationProtocolsTests.ForListener_DnsListenerOffersH2ThenHttp11ForDnsOverHttpsAndDotForDnsOverTls` |
| DnsQuery:RFC8484-5-1 | MUST | DoH is served only over HTTPS. | `DnsTransportCompositionTests.ExpandDnsListenUrls_Https_IsOneConnectionListenerThatIsTlsFromTheFirstByteMarkedDnsOverHttps`, `DnsTransportCompositionTests.ExpandDnsListenUrls_UdpTcpHttpsWithNoPort_IsThePairOn53AndDnsOverHttpsOn443` |
| DnsQuery:RFC8484-4.1-3 | MUST | The DNS ID of a request is answered as sent, 0 included. | `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484ExampleGet_Answers200WithTheDnsMessageAndMaxAgeFromItsTtl`, `DnsOverHttpsHandlerTests.AnswerAsync_Rfc8484ExamplePost_Answers200WithTheDnsMessageAndMaxAgeFromItsTtl`; the RFC 8484 example query carries ID 0 |

## DNS over QUIC (RFC 9250)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC9250-4.1-1 | MUST | The QUIC handshake agrees ALPN `doq`. | `DnsOverQuicProtocolServerTests.Options_AreAdr0092sTransportParametersWithDoqOnly` |
| DnsQuery:RFC9250-4.1.1-1 | MUST | DoQ is served on UDP port 853 by default. | `DnsOverQuicCompositionTests.ExpandDnsListenUrls_QuicWithNoPort_IsOneDatagramListenerThatIsTlsFromTheFirstByteOn853` |
| DnsQuery:RFC9250-4.1.1-2 | MUST NOT | DoQ is not served on port 53. | `DnsOverQuicCompositionTests.FindRefusal_QuicOnPort53_IsRefused`, `DnsOverQuicCompositionTests.ComposeAsync_QuicOnPort53_IsRefusedFailedInitWithTheDecisionsText` |
| DnsQuery:RFC9250-4.2-1 | MUST | The response goes on the query's stream, length-prefixed, and the stream is ended with FIN. | `DnsOverQuicConnectionServerTests.ServeAsync_QueryOnAStream_IsAnsweredOnThatStreamWhichIsThenEndedWithFin`; live: `CurlPortClientQueriesSurlOverDnsTests.A_IsAnsweredWithTheZonesAddress` |
| DnsQuery:RFC9250-4.2-2 | MUST | Each query is answered on its own client-initiated bidirectional stream, independently. | `DnsOverQuicConnectionServerTests.ServeAsync_TwoStreams_AreAnsweredIndependently` |
| DnsQuery:RFC9250-4.2.1-1 | MUST | A query with a non-zero Message ID is a protocol error. | `DnsOverQuicConnectionServerTests.ServeAsync_QueryWithNonZeroId_ClosesTheConnectionWithProtocolError` |
| DnsQuery:RFC9250-4.3.3-1 | SHOULD | A protocol error closes the connection with `DOQ_PROTOCOL_ERROR`. | `DnsOverQuicConnectionServerTests.ServeAsync_QueryWithNonZeroId_ClosesTheConnectionWithProtocolError`, `DnsOverQuicConnectionServerTests.ServeAsync_MalformedStream_ClosesTheConnectionWithProtocolError`, `DnsOverQuicConnectionServerTests.ServeAsync_BytesAfterTheQuery_CloseTheConnectionWithProtocolError` |
| DnsQuery:RFC9250-4.3-1 | MAY | Excessive load closes the connection with `DOQ_EXCESSIVE_LOAD`. | n/a: ADR-0092 amendment 5 - the server never closes with `DOQ_EXCESSIVE_LOAD`, a MAY; the flow past a connection limit is refused instead, `DnsOverQuicProtocolServerTests.WriteRefusalAsync_FirstInitial_SendsOneInitialHoldingConnectionCloseConnectionRefused` (ADR-0092 amendment 2, BL-832) |
| DnsQuery:RFC9250-4.3.1-1 | MUST | A stream the client cancels is not answered. | `DnsOverQuicConnectionServerTests.ServeAsync_StreamResetBeforeItsQueryIsWhole_IsDroppedWithoutAnAnswer` |
| DnsQuery:RFC9250-4.2.2-1 | MUST | A zone transfer over DoQ sends all its responses on the query's stream. | `DnsOverQuicConnectionServerTests.ServeAsync_AnswerWithSeveralMessages_SendsEachLengthPrefixedAndFinAfterTheLast` |
| DnsQuery:RFC9250-4.5-1 | MUST NOT | A query that changes state is not answered from 0-RTT data. | n/a: ADR-0082 issues no session tickets and accepts no 0-RTT, so no early data ever arrives |
| DnsQuery:RFC9250-5.4-1 | SHOULD | Responses are padded to resist traffic analysis. | `DnsOverQuicConnectionServerTests.ServeAsync_QueryWhoseOptCarriesPadding_IsAnsweredWithAPaddingOption` |

## The command line (ADR-0083, ADR-0092 decisions 5 to 7)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| DnsQuery:RFC4501-2-1 | MUST | A `dns:` listen URL's authority names the address and port served. | `CommandLineRunnerExtendedProtocolTests.RunAsync_VerboseDnsWithTheSwitchUnset_BindsTcpThenUdpOnItsPortAndWritesOneStatusLineAndNoHttp3Note`, `DnsTransportOptionTests.Parse_DnsListenUrl_IsRecordedOnlyWhenItGivesAPort`, `ExtendedSchemeDefaultPortsTests.TryGetDefaultPort_AdrSchemes_GiveTheAdrsPort` |
| DnsQuery:ADR0083-6-1 | MUST | `SURL_EXTENSIONS=0` leaves `dns` unregistered. | `CommandLineRunnerExtendedProtocolTests.RunAsync_DnsWithTheSwitchAtZero_RefusesItsSchemeAsAnUnknownScheme`, `ExtendedProtocolServersTests.ComposeExtendedProtocolServers_SwitchAtZero_ComposesNoDnsServer` |
