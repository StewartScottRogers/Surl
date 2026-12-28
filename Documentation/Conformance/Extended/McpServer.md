# MCP server requirement matrix

These are the server-side requirements that `Surl.Extended.Protocol.McpServer` answers for the `mcp`,
`mcps` and `mcp+stdio` schemes (ADR-0083 decision 9). They are written from the Model Context Protocol
specification, revision 2025-06-18 (https://modelcontextprotocol.io/specification/2025-06-18), and the
RFCs it names, which [ADR-0111](../../Planning/Decisions/ADR-0111-how-the-mcp-server-answers-mcp-mcps-and-mcp-stdio.md)
decides by, never from the Curl port's client matrices. Each row binds the server. "Covered by" names
the test (`Class.Method`) that covers the row, or says why the row needs no test, or says `UNCOVERED`
and names the task that will add one (no row is UNCOVERED now). A test class is in `Surl.Extended.Protocol.McpServer.UnitTests`
unless the cell names another project; rows the shared MCP core `Surl.McpServing`
([ADR-0103](../../Planning/Decisions/ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md))
keeps are covered by classes in `Surl.McpServing.UnitTests` (`JsonRpc*`, `McpRequestDispatcherTests`,
`McpStreamSessionTests`, `McpToolMethodsTests`, `McpListCursorTests`, `McpProtocolVersionsTests`,
`McpToolInputSchemaTests`).

IDs are:

- `MCP:<Page>-<n>` for a requirement of a specification page;
- `MCP:Surl-<Decision>-<n>` for a rule ADR-0111 adds where the pages leave the server a choice.

## Base protocol ("Base Protocol > Overview")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Base-1 | MUST | Messages are JSON-RPC 2.0 and UTF-8 encoded. | JsonRpcMessageParserTests.Parse_Request_ReadsIdMethodAndParams, JsonRpcMessageParserTests.Parse_NotUtf8_IsAParseError |
| MCP:Base-2 | MUST | A response carries the same `id` as the request it answers. | McpRequestDispatcherTests.AnswerAsync_InvalidRequestWithAReadableId_EchoesTheId, McpRequestDispatcherTests.AnswerAsync_LifecycleInitializeExample_AnswersThePagesShapeWithTheCallersServerInfoAndCapabilities |
| MCP:Base-3 | MUST | A response holds exactly one of `result` and `error`; an error has an integer `code` and a `message`. | JsonRpcErrorTests.ErrorTable_Members_HaveTheAdrsCodesAndMessages, McpRequestDispatcherTests.AnswerAsync_MalformedJson_AnswersParseErrorWithANullId |
| MCP:Base-4 | MUST NOT | A notification is not answered. | McpRequestDispatcherTests.AnswerAsync_NotificationOrClientResponse_GetsNoResponse |
| MCP:Base-5 | MUST | A request whose `id` is null or not a string or integer is refused (`-32600`, null `id`). | JsonRpcMessageParserTests.Parse_NotARequestOrABadId_IsInvalidRequestWithNoId, McpRequestDispatcherTests.AnswerAsync_RequestWithANullId_AnswersInvalidRequestWithANullId |
| MCP:Base-6 | MUST | A batch (a JSON array) is refused, as this revision removed batching (`-32600`, ADR-0103). | JsonRpcMessageParserTests.Parse_NotARequestOrABadId_IsInvalidRequestWithNoId (its [] and one-element array rows) |
| MCP:Base-7 | MUST | `_meta` in params is accepted and ignored where the server defines no use for it. | McpListCursorTests.TryReadOffset_NoParamsOrNoCursor_StartsAtZero (`tools/list` params), McpMatrixGapTests.ServeAsync_MetaInPingParams_IsIgnored, McpMatrixGapTests.ServeAsync_MetaInToolsCallParams_IsIgnored |
| MCP:Base-8 | MUST NOT | The server sends no request or notification of its own (ADR-0111 decision 1). | McpMatrixGapTests.ServeAsync_FullSession_WritesOnlyResponses, McpMatrixGapTests.ServeAsync_FullSessionOverStdio_WritesOnlyResponses |

## Lifecycle ("Base Protocol > Lifecycle")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Lifecycle-1 | MUST | `initialize` is answered with `protocolVersion`, `capabilities` and `serverInfo`. | McpServerSessionTests.AnswerAsync_LifecycleInitializeExample_AnswersThePagesShapeWithThisServersServerInfo; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStreamableHttp_PrintsTheEchoTool` |
| MCP:Lifecycle-2 | MUST | A supported requested version is answered with the same version. | McpProtocolVersionsTests.Negotiate_RequestedVersion_IsAnsweredWhenSupportedElseTheLatest |
| MCP:Lifecycle-3 | MUST | An unsupported requested version is answered with another version the server supports, the latest (`2025-06-18`), never an error. | McpServerSessionTests.AnswerAsync_InitializeWithAnUnsupportedProtocolVersion_AnswersTheLatestVersionNotAnError |
| MCP:Lifecycle-4 | MUST | Only negotiated capabilities are used; the server advertises `tools` only, with `listChanged` false. | McpServerToolsTests.Initialize_WithTools_AdvertisesTheToolsCapability |
| MCP:Lifecycle-5 | SHOULD NOT | The server sends no request other than pings and logging before `notifications/initialized`. | n/a: the server sends no request at all (MCP:Base-8) |
| MCP:Lifecycle-6 | SHOULD | Requests other than `ping` before `initialize` is answered are refused (`-32600`). | McpServerSessionTests.AnswerAsync_RequestBeforeInitialize_IsRefusedAsNotInitialized |
| MCP:Lifecycle-7 | MUST | A second `initialize` in one session is refused (`-32600`). | McpRequestDispatcherTests.AnswerAsync_SecondInitialize_IsRefusedAsAlreadyInitialized |
| MCP:Lifecycle-8 | MUST | `serverInfo` is `{"name": "surl", "title": "Surl MCP server", "version": ...}` and `instructions` is ADR-0111 decision 1's text. | McpServerIdentityTests.CreateServerInfo_AVersion_IsSurlWithItsTitleAndThatVersion, McpProtocolServerTests.ServeAsync_InitializeByPost_AnswersJsonWithAnMcpSessionId |
| MCP:Lifecycle-9 | SHOULD | On stdio, the server shuts down when the client closes its input. | McpStdioSessionTests.RunAsync_InitializeToolsListAndToolsCall_AnswersEachOnOneLineAndEndsWhenTheInputCloses |
| MCP:Lifecycle-10 | SHOULD | Timeouts for sent requests. | n/a: the server sends no request (MCP:Base-8) |

## Tools ("Server Features > Tools")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Tools-1 | MUST | A server with tools declares the `tools` capability. | McpServerToolsTests.Initialize_WithTools_AdvertisesTheToolsCapability |
| MCP:Tools-2 | MUST | `tools/list` lists each tool with `name`, `description` and an `inputSchema` object. | McpServerToolsTests.ToolsList_EveryOptionOn_ListsTheAdrsFourToolsInOrderEachWithItsSchema; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStdio_PrintsTheEchoTool` |
| MCP:Tools-3 | MUST | `tools/list` is paginated with an opaque `cursor`/`nextCursor`. | McpToolMethodsTests.AnswerList_PageSizeSmallerThanTheToolCount_ReturnsNextCursorAndTheNextPageReturnsTheRest |
| MCP:Tools-4 | MUST | `tools/call` with an unknown tool is a protocol error (`-32602`). | McpToolMethodsTests.AnswerCall_BadParamsOrArguments_AnswersInvalidParamsWithoutRunningTheHandler, McpListDirectoryToolTests.Call_WithoutListDirectories_IsTheCoresUnknownTool |
| MCP:Tools-5 | MUST | Servers validate all tool inputs; arguments breaking the schema are `-32602`. | McpToolMethodsTests.AnswerCall_BadParamsOrArguments_AnswersInvalidParamsWithoutRunningTheHandler, McpToolInputSchemaTests.Check_ValueBreakingTheSchema_NamesTheFirstFailingPath, McpWriteFileToolTests.Call_AnUnknownArgument_IsTheCoresInvalidParams |
| MCP:Tools-6 | MUST | A result's `content` holds text or embedded-resource items in the page's shape. | McpToolMethodsTests.AnswerCall_ToolsPageExampleWithGoodArguments_ReturnsTheHandlersContent, McpReadFileToolTests.Call_Utf8File_ReturnsOneTextBlockInThePagesShape, McpReadFileToolTests.Call_BinaryFile_ReturnsOneEmbeddedResourceWithItsBytes; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.Call_OverStreamableHttp_PrintsTheEchoedText` |
| MCP:Tools-7 | MUST | A failure inside a tool is a result with `isError: true`, not a protocol error. | McpToolMethodsTests.AnswerCall_HandlerThrowsToolFailure_AnswersIsErrorWithFixedTextAndNoneOfItsMessage, McpReadFileToolTests.Call_MissingFile_IsErrorNoSuchFileOrFolder |
| MCP:Tools-8 | SHOULD | `structuredContent` is also given as serialized text for older clients. | McpListDirectoryToolTests.Call_Root_ListsEntriesInOrdinalOrderAsTextAndStructuredContent |
| MCP:Tools-9 | MUST | Servers implement proper access controls: tool file access goes through the content store as the caller, with share access. | McpReadFileToolTests.Call_ShareTheCallerIsNotGranted_IsAnsweredAsMissing, McpWriteFileToolTests.Call_IntoAReadOnlyShare_IsErrorWritingIsNotPermitted |
| MCP:Tools-10 | MUST | Servers sanitize tool outputs: refusals are fixed text and never echo the path's resolution. | McpReadFileToolTests.Call_PathOutsideTheContentStore_IsErrorThePathIsRefused, McpListDirectoryToolTests.Call_PathOutsideTheContentStore_IsErrorThePathIsRefused, McpWriteFileToolTests.Call_PathOutsideTheContentStore_IsErrorThePathIsRefused |
| MCP:Tools-11 | MUST | Servers rate limit tool invocations: at most 16 requests in flight per session. | McpStreamSessionTests.RunAsync_SixteenCallsRun_ReadsTheNextMessageOnlyOnceOneFinishes (the stdio session), McpMatrixGapTests.AnswerRequestAsync_SeventeenRequests_RunsSixteenAndTheSeventeenthWaitsForASlot (the HTTP session; MCP:Surl-Limits-2) |
| MCP:Tools-12 | SHOULD | `notifications/tools/list_changed` when the list changes. | n/a: the list never changes while serving; `listChanged` is false |
| MCP:Tools-13 | MUST | If `outputSchema` is given, structured results conform to it. | n/a: no tool sends `outputSchema` (ADR-0111 decision 2) |
| MCP:Surl-Tools-1 | MUST | `list_directory` is registered only under `--list-directories`; at most 1000 entries, flagged when truncated. | McpListDirectoryToolTests.Call_WithoutListDirectories_IsTheCoresUnknownTool, McpListDirectoryToolTests.Call_MoreThanTheMaximumEntries_IsTruncatedAndFlagged |
| MCP:Surl-Tools-2 | MUST | `read_file` answers UTF-8 as text and other bytes as an embedded `blob`; past `--max-message` it is `isError`. | McpReadFileToolTests.Call_Utf8File_ReturnsOneTextBlockInThePagesShape, McpReadFileToolTests.Call_BinaryFile_ReturnsOneEmbeddedResourceWithItsBytes, McpReadFileToolTests.Call_FileLongerThanTheMessageLimit_IsErrorWithoutReadingIt |
| MCP:Surl-Tools-3 | MUST | `write_file` is registered only under `--allow-uploads`; exactly one of `text` and `base64`; past `--max-filesize` it is `isError` with nothing written. | McpWriteFileToolTests.Call_WithoutAllowUploads_IsTheCoresUnknownTool, McpWriteFileToolTests.Call_BothOrNeitherOfTextAndBase64_IsErrorAndWritesNothing, McpWriteFileToolTests.Call_PastMaxFilesize_IsErrorAndKeepsTheFile |
| MCP:Surl-Tools-4 | MUST | `echo` returns its `text` unchanged. | McpEchoToolTests.Call_Text_ReturnsItUnchangedInThePagesTextShape; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.Call_OverStdio_PrintsTheEchoedText` |
| MCP:Surl-Tools-5 | MUST | A missing or hidden file, a refused path and a denied write each answer decision 2's fixed `isError` text. | McpReadFileToolTests.Call_MissingFile_IsErrorNoSuchFileOrFolder, McpReadFileToolTests.Call_PathOutsideTheContentStore_IsErrorThePathIsRefused, McpWriteFileToolTests.Call_DotFileWithoutServeDotFiles_IsErrorWritingIsNotPermitted |

## Utilities ("Utilities > Ping", "Cancellation", "Progress", "Pagination")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Ping-1 | MUST | `ping` is answered promptly with an empty result, before and after `initialize`. | McpServerSessionTests.AnswerAsync_Ping_AnswersAnEmptyObject, McpRequestDispatcherTests.AnswerAsync_PingBeforeAndAfterInitialize_IsAnsweredWithAnEmptyObject |
| MCP:Cancellation-1 | SHOULD NOT | No response is sent for a request cancelled by `notifications/cancelled`. | McpHttpSessionTests.AcceptAsync_CancelledNotificationNamingARunningRequest_CancelsItAndItsAnswerIsNull, McpStreamSessionTests.RunAsync_CancelledNotificationForARunningCall_CancelsThatHandlersTokenAndWritesNoResponse |
| MCP:Cancellation-2 | MAY | A cancellation naming an unknown or finished request is ignored. | McpStreamSessionTests.RunAsync_CancelledNotificationNamingNoRunningRequest_LeavesTheRunningCallToAnswer, McpHttpSessionTests.AcceptAsync_CancelledNotificationNotNamingTheRunningRequest_LeavesItRunning, McpProtocolServerTests.ServeAsync_CancelledNotificationForNoRunningRequest_Gets202 |
| MCP:Cancellation-3 | MUST | On Streamable HTTP, a cancelled `tools/call` stream ends with no event. | McpEventStreamTests.WriteAsync_ACancelledCall_EndsTheStreamWithNoEvent |
| MCP:Progress-1 | MAY | Progress notifications for a request with a `progressToken`. | n/a: the server sends no notification (MCP:Base-8) |
| MCP:Pagination-1 | MUST | Cursors are opaque; `nextCursor` is omitted on the last page. | McpToolMethodsTests.AnswerList_PageSizeSmallerThanTheToolCount_ReturnsNextCursorAndTheNextPageReturnsTheRest, McpListCursorTests.Encode_Offset_IsItsDecimalTextBase64UrlWithoutPadding |
| MCP:Pagination-2 | SHOULD | An invalid cursor is `-32602`. | McpToolMethodsTests.AnswerList_InvalidCursor_AnswersInvalidParams, McpListCursorTests.TryReadOffset_InvalidCursor_IsRefused |

## stdio ("Base Protocol > Transports > stdio")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Stdio-1 | MUST | The server reads JSON-RPC messages from its standard input and writes them to its standard output, delimited by newlines. | McpStreamSessionTests.RunAsync_InitializeToolsListAndToolsCall_WritesEachResponseOnExactlyOneLine; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStdio_PrintsTheEchoTool` |
| MCP:Stdio-2 | MUST NOT | Messages contain no embedded newline. | McpStreamSessionTests.RunAsync_ToolTextContainsANewline_WritesItEscapedInsideOneLine, JsonRpcResponseWriterTests.WriteSuccess_ResultWithANewline_WritesItEscapedOnOneLine |
| MCP:Stdio-3 | MUST NOT | The server writes nothing to standard output that is not a valid MCP message. | McpStreamSessionTests.RunAsync_NotificationsAndClientResponses_WritesNothing, CommandLineRunnerMcpStdioTests.RunAsync_McpStdioInitialize_StandardOutputHoldsOnlyTheMcpMessage (in `Surl.Console.UnitTests`); live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStdio_PrintsTheEchoTool` |
| MCP:Stdio-4 | MAY | The server writes UTF-8 log strings to standard error. | McpStdioCompositionTests.ServeAsync_Initialize_WritesOnlyMcpMessagesToOutputAndTheStatusLineToTheLog (in `Surl.Composition.UnitTests`) |
| MCP:Stdio-5 | MUST | This server's lifecycle and tools run over the core's stream session, each response on one line. | McpStdioSessionTests.RunAsync_InitializeToolsListAndToolsCall_AnswersEachOnOneLineAndEndsWhenTheInputCloses |
| MCP:Surl-Stdio-1 | MUST | The listen URL is `mcp+stdio:` (or `mcp+stdio://`); a host, port, path, query or fragment is `MalformedUrl` (3). | `ListenUrlParserTests.Parse_McpStdioClaimed_IsAListenUrlWithNoHostAndNoPort`, `ListenUrlParserTests.Parse_McpStdioWithAPart_IsMalformed` (in `Surl.Cli.UnitTests`) |
| MCP:Surl-Stdio-2 | MUST | `mcp+stdio:` with another listen URL, or with an option writing to standard output, is `FailedInit` (2). | `CommandLineRunnerMcpStdioTests.RunAsync_McpStdioBesideAnotherListenUrl_IsRefusedWithFailedInit` (beside another listen URL); `RunAsync_McpStdioInitialize_StandardOutputHoldsOnlyTheMcpMessage` proves `-v` and `--log-level` leave standard output to the MCP message; `RunAsync_McpStdioBesideAnOptionWritingToStandardOutput_IsRefusedWithFailedInit` proves `--trace -`, `--trace-ascii -` and `--log-file -` are `FailedInit` |
| MCP:Surl-Stdio-3 | MUST | A stdio session needs no credential, and `--list-directories`, `--allow-uploads` and anonymous share access still gate the tools. | McpStdioSessionTests.RunAsync_UploadsAllowed_WritesAFileAsTheAnonymousCaller, McpServerToolsTests.ToolsList_DefaultServer_ListsOnlyReadFileAndEcho; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStdioWithoutCredentials_IsNotRefused` |
| MCP:Surl-Stdio-4 | MUST | Messages over `--max-message` are the core's `-32600` carrying the request's own `id`, and the session continues. | McpStdioCompositionTests.ServeAsync_LineLongerThanMaxMessage_AnswersMessageTooLong (in `Surl.Composition.UnitTests`), McpStreamSessionTests.RunAsync_LineOverTheLimit_AnswersInvalidRequestWithItsOwnIdAndContinues |

## Streamable HTTP ("Base Protocol > Transports > Streamable HTTP")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Http-1 | MUST | One MCP endpoint path answers `POST` (and `GET`); it is the listen URL's path, `/mcp` when it has none. | McpProtocolServerTests.ServeAsync_ListenPathOfItsOwn_IsTheEndpointAndItsMetadataPath, McpProtocolServerTests.Constructor_NoListenPath_IsTheDefaultEndpoint; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStreamableHttp_PrintsTheEchoTool` |
| MCP:Http-2 | MUST | Another path is `404` (except the RFC 9728 document and the authorization server's paths). | McpProtocolServerTests.ServeAsync_AnotherPath_Gets404 |
| MCP:Http-3 | MUST | Servers validate `Origin` on all incoming connections; a foreign, `null` or malformed `Origin` is `403`, an absent one accepted. | McpProtocolServerTests.ServeAsync_RefusedOrigin_Gets403, McpProtocolServerTests.ServeAsync_LoopbackOrSameOrigin_IsServed, McpOriginCheckTests.IsAllowed_AnotherOriginOrOneThatDoesNotParse_IsFalse |
| MCP:Http-4 | SHOULD | When running locally, bind only to localhost. | n/a: the listen URL names the address; the `--aihelp` example for `mcp` (the `AiHelpExamples` entry `mcp`, "For a test: serve MCP without accounts") uses `127.0.0.1` |
| MCP:Http-5 | SHOULD | Servers implement proper authentication for all connections (decision 6). | McpProtocolServerTests.ServeAsync_NoTokenWithAnonymousOff_Gets401WithTheResourceMetadataChallenge, McpProtocolServerTests.ServeAsync_TokenNamingNoAccount_Gets401WithInvalidToken |
| MCP:Http-6 | MUST | A `POST` body is one JSON-RPC message; a body the core refuses is `400` with a JSON-RPC error with no `id`. | McpProtocolServerTests.ServeAsync_BodyThatIsNotJson_Gets400WithTheCoresParseErrorAndANullId, McpProtocolServerTests.ServeAsync_InvalidRequestWithAnId_Gets400WithANullId, McpProtocolServerTests.ServeAsync_PostWithNoBody_Gets400WithAParseError |
| MCP:Http-7 | MUST | A `POST` of a notification or response that is accepted is `202 Accepted` with no body. | McpProtocolServerTests.ServeAsync_Notification_Gets202WithNoBody, McpProtocolServerTests.ServeAsync_ClientResponse_Gets202WithNoBody |
| MCP:Http-8 | MUST | A `POST` of a request is answered with `Content-Type: application/json` or `text/event-stream`. | McpProtocolServerTests.ServeAsync_ToolsCall_IsAnsweredOnAnEventStreamWithOneDataEvent, McpProtocolServerTests.ServeAsync_ToolsListOtherThanACall_IsAnsweredWithJson |
| MCP:Http-9 | MUST | `tools/call` is answered as an SSE stream holding its one response; others as `application/json`. | McpProtocolServerTests.ServeAsync_ToolsCall_IsAnsweredOnAnEventStreamWithOneDataEvent, McpProtocolServerTests.ServeAsync_ToolsListOtherThanACall_IsAnsweredWithJson; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.Call_OverStreamableHttp_PrintsTheEchoedText` |
| MCP:Http-10 | SHOULD | The SSE stream eventually holds the response, then the server closes the stream. | McpEventStreamTests.Write_AResponse_IsOneDataLineThenABlankLine, McpProtocolServerTests.ServeAsync_ToolsCall_IsAnsweredOnAnEventStreamWithOneDataEvent |
| MCP:Http-11 | MUST | SSE bytes follow the HTML standard: `data:` lines, `:` comment keep-alives every 15 s, a blank line ending an event. | McpEventStreamTests.WriteAsync_ACallRunningPast15Seconds_WritesAKeepAliveCommentBeforeItsDataEvent, McpEventStreamTests.Write_AResponse_IsOneDataLineThenABlankLine |
| MCP:Http-12 | MUST | A `POST` whose `Accept` lacks either type is `406`; a non-JSON `Content-Type` is `415`. | McpProtocolServerTests.ServeAsync_AcceptMissingAType_Gets406, McpProtocolServerTests.ServeAsync_ContentTypeNotJson_Gets415, McpAcceptFieldTests.AcceptsJsonAndEventStream_ATypeMissingOrExcluded_IsFalse |
| MCP:Http-13 | MUST | `GET` is `text/event-stream` or `405 Method Not Allowed`; this server answers `405` with `Allow: POST, DELETE`. | McpProtocolServerTests.ServeAsync_GetOrAnotherMethodOnTheEndpoint_Gets405AllowingPostAndDelete |
| MCP:Http-14 | MAY | SSE event `id`s and `Last-Event-ID` resumption. | n/a: no event IDs are sent and no stream can be resumed (ADR-0111 decision 4.8) |
| MCP:Http-15 | MUST NOT | A response is not broadcast on several streams. | n/a: each response has exactly one stream, its `POST`'s |
| MCP:Http-16 | MAY | The server assigns a session ID in the `Mcp-Session-Id` header of the `initialize` answer. | McpProtocolServerTests.ServeAsync_InitializeByPost_AnswersJsonWithAnMcpSessionId |
| MCP:Http-17 | SHOULD | The session ID is globally unique and cryptographically secure (32 random bytes, base64url). | McpProtocolServerTests.ServeAsync_InitializeByPost_AnswersJsonWithAnMcpSessionId (the ID is the base64url of the 32 bytes the random source gave) |
| MCP:Http-18 | MUST | The session ID holds only visible ASCII (0x21 to 0x7E). | McpProtocolServerTests.ServeAsync_InitializeByPost_AnswersJsonWithAnMcpSessionId (the ID is base64url, so visible ASCII) |
| MCP:Http-19 | SHOULD | A request without `Mcp-Session-Id` after initialization is `400 Bad Request`. | McpProtocolServerTests.ServeAsync_RequestWithoutASessionIdAfterInitialization_Gets400 |
| MCP:Http-20 | MUST | A request naming an ended or unknown session is `404 Not Found`. | McpProtocolServerTests.ServeAsync_UnknownSession_Gets404, McpProtocolServerTests.ServeAsync_Delete_EndsTheSessionWith204AndItIsThen404 |
| MCP:Http-21 | MAY | The server ends a session at any time (30 minutes idle). | McpProtocolServerTests.ServeAsync_SessionIdleForThirtyMinutes_HasExpiredAndGets404, McpProtocolServerTests.ServeAsync_SessionUsedWithinThirtyMinutes_StaysLive |
| MCP:Http-22 | MAY | `DELETE` with `Mcp-Session-Id` ends the session (`204`). | McpProtocolServerTests.ServeAsync_Delete_EndsTheSessionWith204AndItIsThen404 |
| MCP:Http-23 | MUST | `MCP-Protocol-Version` absent is taken as `2025-03-26`. | McpProtocolServerTests.ServeAsync_RequestWithoutAProtocolVersion_IsTakenAs20250326AndAnswered |
| MCP:Http-24 | MUST | An invalid or unsupported `MCP-Protocol-Version` is `400 Bad Request`. | McpProtocolServerTests.ServeAsync_UnsupportedProtocolVersion_Gets400 |
| MCP:Surl-Http-1 | MUST | A session answers only the login that opened it; another login naming it gets `404`. | McpProtocolServerTests.ServeAsync_SessionOfAnotherLogin_Gets404 |
| MCP:Surl-Http-2 | MUST | An `initialize` carrying `Mcp-Session-Id` is `400`; one past 1000 sessions is `503` with `Retry-After: 60`. | McpProtocolServerTests.ServeAsync_InitializeNamingASession_Gets400, McpProtocolServerTests.ServeAsync_InitializePastTheSessionBound_Gets503WithRetryAfter |
| MCP:Surl-Http-3 | MUST | A body past `--max-message` is `413`, then close. | McpProtocolServerTests.ServeAsync_BodyAnnouncedPastTheMessageLimit_Gets413AndCloses, McpProtocolServerTests.ServeAsync_ChunkedBodyPastTheMessageLimit_Gets413 |
| MCP:Surl-Http-4 | MUST | `mcps` is implicit TLS, listens at port 443 by default, and without `--cert`, `--self-signed` or TLS-SRP exits with `CertificateProblem` ([ADR-0122](../../Planning/Decisions/ADR-0122-how-surl-serves-https-over-tls-srp.md) decisions 2 and 5). The TLS versions and ALPN `http/1.1` it offers, and TLS-SRP being TLS 1.2 only, are not asserted for `mcps` by any test cited here. | `CommandLineRunnerExtendedProtocolTests.RunAsync_McpsWithSelfSigned_ListensAtItsDefaultPort443`, `RunAsync_McpsWithoutACertificate_ExitsWithCertificateProblem`; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStreamableHttp_PrintsTheEchoTool` |
| MCP:Surl-Http-5 | MUST | Checks run in decision 4.2's order: head, path, `Origin`, authorization, method, headers and session, body. | McpMatrixGapTests.ServeAsync_UnknownPathWithForeignOriginNoTokenAndWrongMethod_Gets404, McpMatrixGapTests.ServeAsync_ForeignOriginWithoutAToken_Gets403Not401, McpMatrixGapTests.ServeAsync_UnauthorizedWrongMethod_Gets401Not405, McpMatrixGapTests.ServeAsync_WrongMethodWithoutAcceptOrContentType_Gets405Not406, McpMatrixGapTests.ServeAsync_NoAcceptAndNoContentType_Gets406Not415, McpMatrixGapTests.ServeAsync_WrongContentTypeAndNotJsonBody_Gets415NotAParseError, McpMatrixGapTests.ServeAsync_NotJsonBodyWithAnUnknownSession_Gets400ParseErrorNot404, McpMatrixGapTests.ServeAsync_BodyPastTheLimitWithoutASession_Gets413Not400 |

## Authorization ("Base Protocol > Authorization", RFC 9728, RFC 6750)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Auth-1 | MUST | The server serves OAuth 2.0 Protected Resource Metadata (RFC 9728) at `/.well-known/oauth-protected-resource<endpoint path>`. | McpProtocolServerTests.ServeAsync_MetadataDocument_IsServedWithoutAuthorization |
| MCP:Auth-2 | MUST | The metadata's `authorization_servers` names at least one authorization server (the server's own origin). | McpProtocolServerTests.ServeAsync_MetadataDocument_IsServedWithoutAuthorization |
| MCP:Auth-3 | MUST | A `401` carries `WWW-Authenticate: Bearer` with `resource_metadata` naming the metadata URL. | McpProtocolServerTests.ServeAsync_NoTokenWithAnonymousOff_Gets401WithTheResourceMetadataChallenge; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.Request_WithoutCredentials_IsRefusedWith401AndABearerChallenge` |
| MCP:Auth-4 | MUST | Access tokens are read only from the `Authorization: Bearer` header, never from the query string. | McpProtocolServerTests.ServeAsync_TokenInTheQueryString_IsNotReadAndGets401 |
| MCP:Auth-5 | MUST | A missing or invalid token is `401`; an invalid one adds `error="invalid_token"` (RFC 6750 section 3.1). | McpProtocolServerTests.ServeAsync_NoTokenWithAnonymousOff_Gets401WithTheResourceMetadataChallenge, McpProtocolServerTests.ServeAsync_TokenNamingNoAccount_Gets401WithInvalidToken; live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.Request_WithoutCredentials_IsRefusedWith401AndABearerChallenge` |
| MCP:Auth-6 | MUST | Tokens are validated as issued for this server: configured tokens by account, issued tokens by their `resource` audience. | McpHttpRequestAnswererTests.ServeAsync_TokenIssuedForAnotherResource_Is401InvalidTokenAtTheEndpoint, McpHttpRequestAnswererTests.ServeAsync_IssuedTokenSession_BelongsToTheTokensAccount, McpAuthorizationGrantsTests.AccountOf_TokenForAnotherResource_IsNull, McpProtocolServerTests.ServeAsync_SessionOfANamedAccount_IsAnsweredForThatAccount |
| MCP:Auth-7 | MUST | A malformed authorization request (another `Authorization` scheme) is `400`. | McpProtocolServerTests.ServeAsync_AnotherAuthorizationScheme_Gets400 |
| MCP:Auth-8 | MUST | Insufficient scope is `403`. | n/a: accounts carry no scopes; gates answer inside the tools (ADR-0111 decision 6.1) |
| MCP:Auth-9 | SHOULD NOT | Implementations using stdio do not follow the HTTP authorization flow. | McpStdioSessionTests.RunAsync_InitializeToolsListAndToolsCall_AnswersEachOnOneLineAndEndsWhenTheInputCloses (a session with no credential); live: `CurlPortClientListsAndCallsToolsOnSurlOverMcpTests.List_OverStdioWithoutCredentials_IsNotRefused` |
| MCP:Auth-10 | SHOULD | The authorization server supports RFC 8414 metadata, RFC 7591 registration, PKCE and the RFC 8707 `resource` parameter. | MCP:OAuth-1, MCP:OAuth-2, MCP:OAuth-4 and MCP:OAuth-6 below |
| MCP:Surl-Auth-1 | MUST | No token is accepted as anonymous only under `--allow-anonymous`; a bad token is never served as anonymous. | McpProtocolServerTests.ServeAsync_NoTokenWithAnonymousOn_IsServed, McpProtocolServerTests.ServeAsync_NoTokenWithAnonymousOff_Gets401WithTheResourceMetadataChallenge, McpProtocolServerTests.ServeAsync_TokenNamingNoAccount_Gets401WithInvalidToken, McpMatrixGapTests.ServeAsync_BadTokenUnderAllowAnonymous_Gets401InvalidTokenNotServedAsAnonymous |
| MCP:Surl-Auth-2 | MUST | A bearer token over plain `mcp` is refused as invalid unless `--allow-plaintext-auth`. | BasicAndBearerAuthenticationTests.RecordedPlaintextSecret_Unencrypted_IsForbiddenUnchecked, BasicAndBearerAuthenticationTests.RecordedPlaintextSecret_UnencryptedWithAllowPlaintextAuth_Proceeds (the policy the server asks, in `Surl.Authentication.UnitTests`) |
| MCP:Surl-Auth-3 | MUST | Each refusal waits the failed-login delay. | BasicAndBearerAuthenticationTests.RefusedCredentials_WaitTheRefusalDelay (the policy the server asks, in `Surl.Authentication.UnitTests`) |

## The authorization server (OAuth 2.1, RFC 8414, RFC 7591, RFC 7636, RFC 8707)

ADR-0111 decisions 6.3 and 6.4. The issuer is `<scheme>://<authority>`. Tests are in
`Surl.Extended.Protocol.McpServer.UnitTests`, by class and method.

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:OAuth-1 | MUST | RFC 8414: `/.well-known/oauth-authorization-server` names the issuer, `/authorize`, `/token`, `/register`, `response_types_supported` `code`, the three grants and `code_challenge_methods_supported` `S256`. | `McpHttpRequestAnswererTests.ServeAsync_AuthorizationServerMetadata_IsTheRfc8414Document` |
| MCP:OAuth-2 | SHOULD | RFC 7591: `POST /register` answers `201` with a public client's `client_id` and metadata; a bad redirect URI is `invalid_redirect_uri`, bad metadata `invalid_client_metadata`. | `McpClientRegistrationEndpointTests.ServeAsync_RegisterAClient_Answers201WithAPublicClient`, `..._RegisterWithABadRedirectUri_Is400InvalidRedirectUri`, `..._RegisterWithBadMetadata_Is400InvalidClientMetadata` |
| MCP:OAuth-3 | MUST | OAuth 2.1 section 2.3: redirect URIs are `https` or loopback `http`, without a fragment; an unregistered one is never redirected to. | `McpRedirectUriTests.IsAllowed_Uri_IsHttpsOrLoopbackHttpWithoutAFragment`, `McpAuthorizeEndpointTests.ServeAsync_AuthorizeForAnUnknownClientOrRedirectUri_Is400AndNotRedirected` |
| MCP:OAuth-4 | MUST | RFC 7636: `/authorize` requires `code_challenge` with method `S256`; `/token` refuses a `code_verifier` that does not match it with `invalid_grant`. | `McpAuthorizeEndpointTests.ServeAsync_AuthorizeWithABadParameter_RedirectsTheError`, `McpTokenEndpointTests.ServeAsync_WrongCodeVerifier_IsInvalidGrant`, `McpPkceTests.Verifies_Rfc7636AppendixBPair_IsTrue` |
| MCP:OAuth-5 | MUST | The authorization-code grant: the owner logs in with HTTP Basic (`401` Basic challenge otherwise), the code is redirected with `state`, used once within 10 minutes, and redeemed for an access and a refresh token the MCP endpoint accepts. | `McpHttpRequestAnswererTests.ServeAsync_AuthorizationCodeWithPkce_IssuesATokenTheEndpointAccepts`, `McpAuthorizeEndpointTests.ServeAsync_AuthorizeWithoutTheOwnersLogin_Is401WithABasicChallenge`, `McpTokenEndpointTests.ServeAsync_CodeUsedTwice_IsInvalidGrantTheSecondTime`, `..._CodeOlderThanTenMinutes_IsInvalidGrant` |
| MCP:OAuth-6 | MUST | RFC 8707: tokens are bound to `resource` (this endpoint when none is given; another is `invalid_target`), and a token issued for another resource is `401` `error="invalid_token"` at the endpoint. | `McpHttpRequestAnswererTests.ServeAsync_TokenIssuedForAnotherResource_Is401InvalidTokenAtTheEndpoint`, `McpTokenEndpointTests.ServeAsync_BadTokenRequest_Is400WithItsError` |
| MCP:OAuth-7 | MUST | `client_credentials` authenticates an account by `client_secret_basic` or `client_secret_post`, answers an access token only, and refuses `401` `invalid_client`. | `McpTokenEndpointTests.ServeAsync_ClientCredentialsByBasic_IssuesAnAccessTokenOnly`, `..._ClientCredentialsInTheBody_IssuesAnAccessToken`, `..._ClientCredentialsRefused_Is401InvalidClient` |
| MCP:OAuth-8 | MUST | OAuth 2.1 section 4.3.1: a refresh token is rotated on use; the used one is `invalid_grant`, as is one past 24 hours. | `McpTokenEndpointTests.ServeAsync_RefreshToken_IsRotatedOnUse`, `..._RefreshTokenOlderThanADay_IsInvalidGrant` |
| MCP:OAuth-9 | MUST | An access token older than 1 hour is `401` `error="invalid_token"` at the endpoint. | `McpHttpRequestAnswererTests.ServeAsync_ExpiredAccessToken_Is401InvalidToken` |
| MCP:OAuth-10 | MUST | Token and registration answers carry `Cache-Control: no-store`; errors are RFC 6749 section 5.2's object (`invalid_request`, `unsupported_grant_type`, `invalid_grant`, `invalid_target`). | `McpTokenEndpointTests.ServeAsync_BadTokenRequest_Is400WithItsError` |
| MCP:Surl-OAuth-1 | MUST | At most 1000 live clients, codes, access tokens and refresh tokens; past one, `503` `Retry-After: 60`, or `temporarily_unavailable` from `/authorize`. | `McpClientRegistrationEndpointTests.ServeAsync_RegisterPastTheClientBound_Is503`, `McpTokenEndpointTests.ServeAsync_TokensPastTheBound_Is503`, `McpAuthorizeEndpointTests.ServeAsync_AuthorizePastTheCodeBound_RedirectsTemporarilyUnavailable` |
| MCP:Surl-OAuth-2 | MUST | Every authorization-server path checks `Origin` (`403`) and its one method (`405` with `Allow`); a `POST` body past `--max-message` is `413`. | `McpHttpRequestAnswererTests.ServeAsync_AuthorizationServerPathFromAForeignOrigin_Is403`, `..._AuthorizationServerPathWithAnotherMethod_Is405`, `McpTokenEndpointTests.ServeAsync_TokenRequestPastTheMessageLimit_Is413` |

## Errors and limits (ADR-0111 decision 7; ADR-0006)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| MCP:Errors-1 | MUST | JSON-RPC failures carry ADR-0103 decision 1's codes and messages; `-32603` never carries exception text. | JsonRpcErrorTests.ErrorTable_Members_HaveTheAdrsCodesAndMessages, McpToolMethodsTests.AnswerCall_HandlerThrowsAnythingElse_AnswersInternalErrorWithoutItsText |
| MCP:Errors-2 | MUST | `-32002` is never sent, as no resources are served. | McpMatrixGapTests.ServeAsync_ResourceRequest_IsMethodNotFoundAndNeverMinus32002 (the core answers `resources/*` as `-32601` while no resource is registered), McpResourceMethodsTests.AnswerAsync_ResourceMethodWithNoResourceRegistered_IsMethodNotFound |
| MCP:Surl-Limits-1 | MUST | `--max-message` bounds every JSON-RPC message on both transports, in place of the core's 4 MiB default. | McpProtocolServerTests.ServeAsync_BodyAnnouncedPastTheMessageLimit_Gets413AndCloses, McpServerSessionTests.CreateOptions_CarriesThisServersIdentityAndTheMessageLimit, McpStdioCompositionTests.ServeAsync_LineLongerThanMaxMessage_AnswersMessageTooLong (in `Surl.Composition.UnitTests`) |
| MCP:Surl-Limits-2 | MUST | At most 16 requests are in flight per HTTP session; a 17th waits. | McpMatrixGapTests.AnswerRequestAsync_SeventeenRequests_RunsSixteenAndTheSeventeenthWaitsForASlot |
| MCP:Surl-Limits-3 | MUST | Past `--max-connections` or `--max-connections-per-address` the answer is `503`, no body, then close. | McpProtocolServerTests.WriteRefusalAsync_Writes503WithNoBodyAndCompletesWrites (the answer; the limits themselves are the connection server's) |
