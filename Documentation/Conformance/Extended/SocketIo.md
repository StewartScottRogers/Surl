# Socket.IO requirement matrix

The server-side requirements `Surl.Extended.Protocol.SocketIo` answers, for the `socketio` and
`socketios` schemes (ADR-0083 decision 9). Written from the Engine.IO protocol, 4th version (cited as
EIO; github.com/socketio/engine.io-protocol `main`, commit
`f21de7b00ed09b3bbad2807db718ea5d6bc36aba`), the Socket.IO protocol, 5th version (cited as SIO;
github.com/socketio/socket.io-protocol `main`, commit `4f633dd6a4445492d57af3b27ddd2d336014f1f1`),
both read 2026-11-05, and RFC 6455 for the WebSocket transport: the specifications
[ADR-0120](../../Planning/Decisions/ADR-0120-how-the-socket-io-server-answers-socketio-and-socketios.md)
decides by, never the Curl port's client matrix. Each row binds the server; "Covered by" names the
task that proves it, until that task replaces its ID with the named test, or says why the row needs
no test here.

IDs are `SocketIo:EIO-<section>-<n>` and `SocketIo:SIO-<section>-<n>` for the specifications, and
`SocketIo:Surl-<decision>-<n>` for a rule ADR-0120 adds where the specifications leave the server a
choice. Client-only requirements (sending the `sid` on later requests, at most one `GET` and one
`POST` at a time, choosing when to upgrade, considering the connection closed when no ping arrives)
are not rows; the server's answer to a client that breaks one is. The HTTP long-polling transport
and its upgrade (BL-762) follow ADR-0120 decision 2 and amendment 2.

## Packet encoding (EIO "Protocol", "Packet encoding"; SIO "Exchange protocol", "Packet encoding")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:EIO-Encoding-1 | MUST | An Engine.IO packet is its type character `0` to `6` then its payload; over WebSocket each packet is one message, text payloads in text messages and binary `message` payloads in binary messages with no type prefix. | `EngineIoPacketCodecTests.TryReadText_EachPacketTypeOfTheSpecification_ReadsItAndWritesItBackByteForByte`, `EngineIoPacketCodecTests.ReadBinary_BinaryWebSocketMessage_IsABinaryMessagePacketSentBackAsItsBareBytes`, `EngineIoPollingPayloadTests.TrySplit_TextAndBinaryPacketsSeparatedByRecordSeparator_ReadsEachAndJoinsBackByteForByte` |
| SocketIo:SIO-Encoding-1 | MUST | A Socket.IO packet is `<type>[<attachments>-][<namespace>,][<ack id>][<JSON payload>]`, the namespace only when it is not `/`; each SIO "Examples" encoding is read and written byte for byte (`0`, `0/admin,{"sid":"oSO0OpakMV_3jnilAAAA"}`, `4{"message":"Not authorized"}`, `2["foo"]`, `2/admin,["bar"]`, `212["foo"]`, `3/admin,13["bar"]`, `1`, `1/admin,`). | `SocketIoPacketReaderTests.TryRead_EachExampleOfTheSpecification_ReadsItAndWritesItBackByteForByte` |
| SocketIo:SIO-Encoding-2 | MUST | Binary packets carry their attachment count: `51-["baz",{"_placeholder":true,"num":0}]`, `52-/admin,["baz",{"_placeholder":true,"num":0},{"_placeholder":true,"num":1}]`, `61-15["bar",{"_placeholder":true,"num":0}]`. | `SocketIoPacketReaderTests.TryRead_EachExampleOfTheSpecification_ReadsItAndWritesItBackByteForByte`, `SocketIoPacketWriterTests.Write_BinaryAckWithTwoAttachmentsAnIdAndANamespace_WritesCountDashNamespaceThenId` |
| SocketIo:Surl-6-1 | MUST | A binary packet with a count below 1, a placeholder `num` out of range or used twice, or a placeholder object with other members, is refused as malformed (ADR-0120 decision 6). | `SocketIoPayloadCheckTests.IsValid_BinaryEventWithBadPlaceholders_IsMalformed`, `SocketIoPacketReaderTests.TryRead_MalformedPacket_IsRefused` |
| SocketIo:Surl-2-1 | MUST | A text message that is empty, or whose type character is outside `0` to `6`, is refused as malformed (ADR-0120 decision 2). | `EngineIoPacketCodecTests.TryReadText_EmptyOrTypeCharacterOutsideZeroToSix_IsMalformed` |

## Path, version and the WebSocket transport (EIO "Request path", "Query parameters", "WebSocket", "Handshake"; RFC 6455)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:EIO-Path-1 | MUST | The Engine.IO path is `/socket.io/`; any other path is `404` with no body (ADR-0120 decision 1). | `SocketIoRequestAnswererTests.AnswerAsync_PathOtherThanSocketIo_Is404WithNoBody` |
| SocketIo:EIO-Query-1 | MUST | A request whose `EIO` is absent or not `4` is answered `400` `{"code":5,"message":"Unsupported protocol version"}` before any upgrade. | `SocketIoRequestAnswererTests.AnswerAsync_RefusedQuery_Is400WithItsCodedBody` |
| SocketIo:EIO-Query-2 | MUST | A request whose `transport` is absent or neither `websocket` nor `polling` is answered `400` `{"code":0,"message":"Transport unknown"}`. | `SocketIoRequestAnswererTests.AnswerAsync_RefusedQuery_Is400WithItsCodedBody` |
| SocketIo:Surl-1-1 | MUST | A request without `sid` whose method is not `GET` is `400` `{"code":2,"message":"Bad handshake method"}`; a `sid` no session has is `400` `{"code":1,"message":"Session ID unknown"}` (ADR-0120 decision 1). | `SocketIoRequestAnswererTests.AnswerAsync_RefusedQuery_Is400WithItsCodedBody` |
| SocketIo:EIO-Handshake-1 | MUST | `GET /socket.io/?EIO=4&transport=websocket` is upgraded (`101`) and opens a WebSocket-only session. | `SocketIoRequestAnswererTests.AnswerAsync_WebSocketHandshake_Is101WithTheAcceptKeyThenTheSessionIsForgottenAtItsEnd` |
| SocketIo:EIO-WebSocket-1 | MUST | A second WebSocket for a session that has one or is probing one, or a WebSocket request whose `Upgrade` does not list `websocket`, is refused `400` `{"code":3,"message":"Bad request"}`. | `SocketIoRequestAnswererTests.AnswerAsync_SecondWebSocketForALiveSession_IsCode3`, `SocketIoRequestAnswererTests.AnswerAsync_WebSocketRequestThatIsNotAnUpgrade_IsCode3`, `SocketIoWebSocketTransportTests.UpgradeAnswer_SessionAlreadyProbing_IsCode3`, `SocketIoWebSocketTransportTests.UpgradeAnswer_WebSocketSession_IsCode3AndSoAreItsPolls`, `SocketIoWebSocketTransportTests.UpgradeAnswer_WithSidButNotAnUpgrade_IsCode3` |
| SocketIo:RFC6455-4.2-1 | MUST | The upgrade request is checked and refused as `Surl.WebSocket` does, with no subprotocol chosen (ADR-0071, ADR-0084 decision 2). | `SocketIoRequestAnswererTests.AnswerAsync_UpgradeWithAWrongVersion_IsRefusedAsSurlWebSocketDoes` (the server applies the checks), `WebSocketUpgradeChecksTests.FindRefusal_MethodNotGet_Refuses405WithAllowGet`, `WebSocketUpgradeChecksTests.FindRefusal_NoKey_Refuses400`, `WebSocketUpgradeChecksTests.FindRefusal_Version8_Refuses426WithVersion13` (`Surl.WebSocket` owns the checks). No test asserts that the 101 carries no `Sec-WebSocket-Protocol`: that half is UNCOVERED (BL-2392) |
| SocketIo:Surl-0-1 | MUST | `socketios` is the same server inside TLS from the first byte; without `--cert`, `--self-signed` or TLS-SRP ([ADR-0122](../../Planning/Decisions/ADR-0122-how-surl-serves-https-over-tls-srp.md) decision 5) the listener fails with `CertificateProblem` (58). | `PinnedCurlPortClientTalksToSurlOverSocketIoTests.Emit_OverTls_IsEchoedByteForByte` (`Integration`; `socketios` served inside TLS), `ImplicitTlsSchemeServerTests.ServeAsync_Exchange_HandsTheConnectionAndContextToTheServerItRegisters`. The `CertificateProblem` (58) without a certificate is UNCOVERED: no test runs `socketios` without one (BL-2392) |
| SocketIo:EIO-Polling-1 | MUST | HTTP long-polling: the handshake `GET` answered `200` `text/plain; charset=UTF-8` with the open packet, a held `GET` answered when a packet is queued with every queued packet joined by `\x1e`, a `POST` split at `\x1e` and answered `200` `text/html` `ok`, binary as `b`-prefixed base64 and a `Content-Type: application/octet-stream` body read as one binary packet. | `SocketIoPollingAnswererTests.Open_HandshakeGet_Is200WithTheOpenPacketOfferingTheWebSocketUpgrade`, `SocketIoPollingAnswererTests.Post_PacketsJoinedByRecordSeparator_IsOkAndEachIsAnsweredOnTheNextPoll`, `SocketIoPollingAnswererTests.Poll_NothingQueued_IsHeldUntilAPacketIsQueued`, `SocketIoPollingAnswererTests.Poll_BinaryEventAndItsAttachment_AreEchoedWithTheAttachmentAsBPrefixedBase64`, `SocketIoPollingAnswererTests.Post_OctetStreamBody_IsOneBinaryPacket` |
| SocketIo:Surl-2-4 | MUST | A polling session is ended by the heartbeat (a held `GET` answered `2` for the ping, then `1` once the session ends), the connect timeout, a client `1` (still `ok`) or shutdown; a later request is code 1 (ADR-0120 amendment 2). | `SocketIoPollingAnswererTests.Poll_Heartbeat_AnswersTheHeldPollWithAPingThenTheEndWithAClose`, `SocketIoPollingAnswererTests.Post_EngineIoClose_IsOkAndEndsTheSession`, `SocketIoPollingAnswererTests.Open_ServerShuttingDown_EndsTheSession` |
| SocketIo:Surl-2-5 | MUST | A polling `POST` whose body is empty, not Engine.IO packets, not read whole, or holds a packet that is a protocol error, is code 3 and closes the session; a method other than `GET` or `POST` is code 3 (ADR-0120 amendment 2). | `SocketIoPollingAnswererTests.Post_BodyThatIsAProtocolError_IsCode3AndTheSessionIsClosed`, `SocketIoPollingAnswererTests.Post_WithoutABody_IsCode3AndTheSessionIsClosed`, `SocketIoPollingAnswererTests.Post_BodyNotReadWhole_IsCode3AndTheSessionIsClosed`, `SocketIoPollingAnswererTests.AnswerAsync_MethodOtherThanGetOrPost_IsCode3` |
| SocketIo:EIO-Polling-2 | MUST | An unknown `sid` on a poll or post is `400` code 1; a second concurrent `GET` or `POST` is `400` code 3 and closes the session (a held `GET` is answered `1`). | `SocketIoPollingAnswererTests.AnswerAsync_UnknownSid_IsCode1`, `SocketIoPollingAnswererTests.AnswerAsync_SidReservedForAWebSocket_IsCode3`, `SocketIoPollingAnswererTests.Poll_SecondConcurrentGet_IsCode3AndTheSessionIsClosed`, `SocketIoPollingAnswererTests.Post_SecondConcurrentPost_IsCode3AndTheSessionIsClosed` |
| SocketIo:EIO-Upgrade-1 | MUST | The upgrade from polling: `2probe` answered `3probe`, a held `GET` (and every `GET` until `5`) answered `6` (noop), and `5` moving the session to the WebSocket, after which a polling request is code 3 and packets queued meanwhile go over the WebSocket. | `SocketIoWebSocketTransportTests.ProbeThenServeAsync_TwoProbeThenFive_AnswersThreeProbeAndNoopsThePollsThenMovesTheSession`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_PacketsQueuedDuringTheUpgrade_AreSentOverTheWebSocket` |
| SocketIo:Surl-2-6 | MUST | A probing WebSocket whose first packet is not `2probe`, or whose next is not `5`, is closed `1002`; a WebSocket Close is answered `1000`; a vanished client, a failed connection or the session ending gets nothing; each leaves the session on polling, and a WebSocket Ping while probing is answered with a Pong (ADR-0120 amendment 2). | `SocketIoWebSocketTransportTests.ProbeThenServeAsync_FirstPacketNotTwoProbe_ClosesTheWebSocketWithProtocolErrorAndKeepsPolling`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_PacketAfterThreeProbeNotFive_ClosesTheWebSocketAndPollsAreHeldAgain`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_WebSocketCloseAfterThreeProbe_IsAnsweredWithANormalClose`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_ClientGoneBeforeTwoProbe_WritesNothingAndKeepsTheSession`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_ConnectionFailsWhileProbing_WritesNothing`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_SessionEndsWhileProbing_EndsTheWebSocketWithNothingWritten`, `SocketIoWebSocketTransportTests.ProbeThenServeAsync_WebSocketPingWhileProbing_IsAnsweredWithAPong` |

## The open packet and the heartbeat (EIO "Handshake", "Heartbeat")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:EIO-Open-1 | MUST | The session's first packet is `open`: `0{"sid":"<20 characters>","upgrades":[],"pingInterval":25000,"pingTimeout":20000,"maxPayload":<--max-message>}`, the `sid` 15 random bytes in base64url (ADR-0120 decision 3). | `SocketIoSessionTests.RunAsync_Upgrade_SendsTheOpenPacketFirst` |
| SocketIo:Surl-2-2 | MUST | `upgrades` is `[]` on a WebSocket session and `["websocket"]` on a polling one (ADR-0120 decision 2). | `SocketIoSessionTests.RunAsync_Upgrade_SendsTheOpenPacketFirst`, `SocketIoPollingAnswererTests.Open_HandshakeGet_Is200WithTheOpenPacketOfferingTheWebSocketUpgrade` |
| SocketIo:EIO-Heartbeat-1 | MUST | The server sends `2` `pingInterval` after the open packet and after each pong, on the injected `TimeProvider`. | `SocketIoSessionTests.RunAsync_Heartbeat_PingsEveryPingIntervalAfterThePong` |
| SocketIo:EIO-Heartbeat-2 | SHOULD | No `3` within `pingTimeout` of a `2` closes the session, WebSocket Close `1000`. | `SocketIoSessionTests.RunAsync_NoPongWithinPingTimeout_ClosesNormally` |
| SocketIo:Surl-2-3 | MUST | A client `1` ends the session (WebSocket Close `1000`); a client `2` other than `2probe`, a pong with no ping outstanding, and `6` are ignored; a client `0`, or `5` outside an upgrade, closes the WebSocket `1002` (ADR-0120 decisions 2 and 3). | `SocketIoSessionTests.RunAsync_EngineIoClose_ClosesNormally`, `SocketIoSessionTests.RunAsync_ClientPingAndNoop_AreIgnored`, `SocketIoSessionTests.RunAsync_Heartbeat_PingsEveryPingIntervalAfterThePong` (the unasked pong), `SocketIoSessionTests.RunAsync_ProtocolErrorBeforeConnecting_ClosesWithProtocolError` |

## Namespaces and authentication (SIO "Connection to a namespace", "History"; ADR-0120 decision 4)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:SIO-Connect-1 | MUST | A session whose first Socket.IO packet is not a CONNECT is closed. | `SocketIoSessionTests.RunAsync_ProtocolErrorBeforeConnecting_ClosesWithProtocolError` (an event before any CONNECT) |
| SocketIo:SIO-Connect-2 | MUST | A CONNECT that is allowed is answered with a CONNECT carrying `{"sid":"…"}` on the same namespace (`40{"sid":"…"}`, `40/admin,{"sid":"…"}`), the id fresh and independent of the Engine.IO `sid`. | `SocketIoSessionTests.Connect_MainNamespaceWithAGoodToken_IsAnsweredWithAFreshSid`, `SocketIoSessionTests.Connect_NamedNamespaceWithAUserNameAndPassword_IsAnsweredOnThatNamespace` |
| SocketIo:SIO-Connect-3 | MUST | A CONNECT that is not allowed is answered with a CONNECT_ERROR whose payload is an object with `message`. | `SocketIoSessionTests.Connect_BadOrMissingAuth_IsConnectErrorAndTheSessionStaysOpen`, `SocketIoSessionTests.Connect_UnknownNamespace_IsConnectErrorWithoutJudgingTheLogin` |
| SocketIo:Surl-4-1 | MUST | The namespaces served are `/` and the listen URL's path; any other is CONNECT_ERROR `{"message":"Invalid namespace"}`. | `SocketIoServedNamespacesTests.FromListenPath_NamedPath_ServesTheMainNamespaceAndThePathWithoutItsTrailingSlash`, `SocketIoSessionTests.Connect_UnknownNamespace_IsConnectErrorWithoutJudgingTheLogin` |
| SocketIo:SIO-Connect-4 | MAY | A client may connect several namespaces over one session; a CONNECT for one already connected is ignored (ADR-0120 decision 4). | `SocketIoSessionTests.Disconnect_OneOfTwoNamespaces_LeavesItAndKeepsTheOther`, `SocketIoSessionTests.Connect_NamespaceAlreadyConnected_IsIgnored` |
| SocketIo:Surl-4-2 | MUST | Without `--allow-anonymous`, a CONNECT whose payload carries no `token` and no `username` and `password` is CONNECT_ERROR `{"message":"Not authorized"}`. | `SocketIoSessionTests.Connect_BadOrMissingAuth_IsConnectErrorAndTheSessionStaysOpen`, `SocketIoSessionTests.Connect_AnonymousAllowed_ConnectsWithoutCredentials` |
| SocketIo:Surl-4-3 | MUST | `token` is judged as the empty-name account's password and `username`/`password` as that account's login, through `IAuthenticationPolicy.CheckPasswordLoginAsync` with the connection's `TlsSession`; a refusal is CONNECT_ERROR `{"message":"Not authorized"}` after the refusal delay, naming nothing. | `SocketIoConnectCredentialsTests.Read_Credentials_AreTheLoginItNames`, `SocketIoConnectCredentialsTests.Read_NoCredentials_IsALoginWithoutNameOrPassword`, `SocketIoSessionTests.Connect_BadOrMissingAuth_IsConnectErrorAndTheSessionStaysOpen`; the refusal delay is the policy's (`Surl.Authentication`) |
| SocketIo:Surl-4-4 | MUST | A password over plain `socketio` is refused without `--allow-plaintext-auth`; `socketios` logs in by default. | n/a here: the server hands the connection's `TlsSession` to the policy (`SocketIoConnectCredentialsTests.Read_NoCredentials_IsALoginWithoutNameOrPassword`), and `Surl.Authentication`'s policy judges plain text. UNCOVERED: no test shows `socketio` refusing a password without `--allow-plaintext-auth`, nor `socketios` accepting it (BL-2392) |
| SocketIo:Surl-4-5 | MUST | A CONNECT payload that is present and not a JSON object is a protocol error. | `SocketIoSessionTests.RunAsync_ProtocolErrorBeforeConnecting_ClosesWithProtocolError` (a CONNECT payload that is not an object) |
| SocketIo:Surl-4-6 | MUST | A session with no namespace connected for `--head-timeout` (from its open packet or its last DISCONNECT) is closed, WebSocket Close `1000`. | `SocketIoSessionTests.RunAsync_NoNamespaceConnectedWithinTheHeadTimeout_ClosesNormally`, `SocketIoSessionTests.Disconnect_LastNamespace_StartsTheConnectTimeout` |
| SocketIo:Surl-4-7 | MUST | An `Authorization` field on the upgrade is ignored; the login is the CONNECT payload's alone. | `SocketIoRequestAnswererTests.AnswerAsync_AbsoluteFormTargetWithAnAuthorizationField_IsUpgradedWithoutJudgingIt` |

## Events, acknowledgements and disconnection (SIO "Sending and receiving data", "Acknowledgement", "Disconnection from a namespace")

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:SIO-Event-1 | MUST | An EVENT whose payload is not a non-empty array with a string first is a protocol error that closes the connection. | `SocketIoSessionTests.RunAsync_MalformedSocketIoPacketAfterConnecting_ClosesWithProtocolError` |
| SocketIo:Surl-5-1 | MUST | An EVENT without an ack id is echoed to its sender on the same namespace, its array byte for byte (`42["hello",1]` answered `42["hello",1]`). | `SocketIoSessionTests.Event_WithoutAckId_IsEchoedByteForByteOnItsNamespace` |
| SocketIo:Surl-5-2 | MUST | An EVENT named `broadcast` is sent to every session connected to that namespace on the listener, its sender included, once each. | `SocketIoSessionTests.Event_NamedBroadcast_ReachesEverySessionOnItsNamespaceOnce` |
| SocketIo:Surl-5-3 | MUST | An EVENT for a namespace the session has not connected is dropped. | `SocketIoSessionTests.Event_ForANamespaceNotConnected_IsDropped` |
| SocketIo:SIO-Ack-1 | MUST | An EVENT with an ack id is answered by an ACK with the same id; its payload is the event's arguments, an array possibly empty (`421["hello",1]` answered `431[1]`), and the event is not echoed. | `SocketIoSessionTests.Event_WithAnAckId_IsAnsweredWithAnAckCarryingItsArgumentsAndNotEchoed`, `SocketIoEventPayloadTests.Arguments_Event_IsTheArrayWithoutItsNameByteForByte` |
| SocketIo:Surl-5-4 | MUST | A client ACK or BINARY_ACK (the server asks for none) is read, attachments included, and dropped. | `SocketIoSessionTests.Ack_FromTheClient_IsReadWithItsAttachmentsAndDropped` |
| SocketIo:SIO-Disconnect-1 | MUST | A client DISCONNECT leaves its namespace with no answer; the session stays while another namespace is connected. | `SocketIoSessionTests.Disconnect_OneOfTwoNamespaces_LeavesItAndKeepsTheOther` |
| SocketIo:Surl-5-5 | MUST | A client CONNECT_ERROR, or a Socket.IO packet type outside 0 to 6, is a protocol error. | `SocketIoPacketReaderTests.TryReadFromClient_ConnectErrorOrMalformed_IsRefused`, `SocketIoPacketReaderTests.TryRead_MalformedPacket_IsRefused` |

## Binary attachments (SIO "Packet encoding"; ADR-0120 decision 6)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:SIO-Binary-1 | MUST | A BINARY_EVENT or BINARY_ACK is followed by its N attachments as binary `message` packets, which belong to it and are not packets of their own; a text packet before they have all arrived is a protocol error. | `SocketIoSessionTests.Event_BinaryWithAttachment_IsEchoedWithTheSameAttachment`, `SocketIoSessionTests.RunAsync_TextMessageBeforeEveryAttachment_ClosesWithProtocolError`, `SocketIoSessionTests.RunAsync_BinaryMessageWithNoBinaryPacketAwaitingIt_ClosesWithProtocolError` |
| SocketIo:SIO-Binary-2 | MUST | A BINARY_EVENT is echoed (or broadcast) as a BINARY_EVENT with the same placeholders and the same attachments in order, byte for byte. | `SocketIoSessionTests.Event_BinaryWithAttachment_IsEchoedWithTheSameAttachment` |
| SocketIo:SIO-Binary-3 | MUST | A BINARY_EVENT with an ack id is answered by a BINARY_ACK with the same id, count and attachments. | `SocketIoSessionTests.Event_BinaryWithAnAckId_IsAnsweredWithABinaryAckCarryingTheAttachments` |

## Limits and shutdown (ADR-0120 decision 7)

| ID | Level | Requirement | Covered by |
| --- | --- | --- | --- |
| SocketIo:EIO-MaxPayload-1 | MUST | An Engine.IO packet over `maxPayload` (`--max-message`) closes the session, WebSocket Close `1009`. | `SocketIoSessionTests.RunAsync_TextMessagePastMaxPayload_ClosesWithMessageTooBig`, `SocketIoSessionTests.RunAsync_FragmentedMessagePastMaxPayload_ClosesWithMessageTooBig` |
| SocketIo:Surl-7-1 | MUST | More than 64 attachments in one packet is a protocol error (`1002`); a text part and attachments together over `--max-message` close the session `1009`. | `SocketIoPacketReaderTests.TryRead_MalformedPacket_IsRefused` (the count), `SocketIoSessionTests.RunAsync_MalformedSocketIoPacketAfterConnecting_ClosesWithProtocolError` (a refused packet closes `1002`), `SocketIoSessionTests.RunAsync_AttachmentsPastMaxPayload_ClosesWithMessageTooBig` |
| SocketIo:Surl-7-6 | MUST | A polling `POST` body past `maxPayload` (`--max-message`) or the upload limit, or attachments posted past `maxPayload` together, is `413` with no body and closes the session. | `SocketIoPollingAnswererTests.Post_BodyPastMaxPayload_Is413AndTheSessionIsClosed`, `SocketIoPollingAnswererTests.Post_BodyPastTheUploadLimitWithNoMessageLimit_Is413`, `SocketIoPollingAnswererTests.Post_AttachmentsPastMaxPayload_Is413` |
| SocketIo:Surl-7-2 | MUST | A namespace name over 128 bytes, an ack id over 15 digits, or JSON nested over 64 levels is a protocol error. | `SocketIoPacketReaderTests.TryRead_NamespaceOf129Bytes_IsRefused`, `SocketIoPacketReaderTests.TryRead_MalformedPacket_IsRefused` (ack id of 16 digits), `SocketIoPacketReaderTests.TryRead_PayloadNestedSixtyFiveLevels_IsRefused` |
| SocketIo:Surl-7-3 | MUST | 1024 sessions a listener; the next new session's upgrade or handshake poll is `503` with no body. | `SocketIoRequestAnswererTests.AnswerAsync_ListenerHolding1024Sessions_Is503WithNoBody`, `SocketIoPollingAnswererTests.Open_ListenerHolding1024Sessions_Is503WithNoBody`, `SocketIoSessionsTests.TryReserve_ListenerHoldingMaxSessions_ReturnsNull` |
| SocketIo:Surl-7-4 | MUST | A session with more than 1048576 bytes unsent is closed, WebSocket Close `1008`. | `SocketIoSessionTests.Deliver_MoreThanTheUnsentLimit_ClosesWithPolicyViolation`, `SocketIoOutboxTests.TryQueue_PastTheLimitUntilWritten_IsRefusedThenTakenOnceWritten` |
| SocketIo:Surl-7-5 | MUST | A limit's cancellation (`--idle-timeout`, `--max-time`) sends each connected namespace a DISCONNECT, then closes the WebSocket `1001`, within a one-second write window; shutdown, after the engine's grace, writes nothing more (ADR-0059; ADR-0120 amendment 1). | `SocketIoSessionTests.RunAsync_CancelledForALimit_SaysDisconnectOnEachNamespaceThenGoingAway`, `SocketIoSessionTests.RunAsync_CancelledForALimitWhileWritesAreHeld_GivesUpOnTheFarewellAfterOneSecond`, `SocketIoSessionTests.RunAsync_CancelledAtShutdown_WritesNothingMore` |

## Live client (BL-456; ADR-0083 decisions 1 to 3)

`PinnedCurlPortClientTalksToSurlOverSocketIoTests` (`Integration`, in `Surl.Conformance.UnitTests`) runs the
Curl port client `CurlPortBuilds.json` pins against a live `surl socketio://` and `socketios://`, with
`--max-time 3` so the server's DISCONNECT ends the client's read. Each assertion is the rule's own, never
what the client prints beyond the bytes the server was required to send. The tests are inconclusive where no
pinned client is installed. Listen URLs have no path, so the CLI serves the main namespace only; a client
joining another is the refusal below.

| Row | Live test |
| --- | --- |
| SocketIo:SIO-Connect-2, SocketIo:Surl-5-1, SocketIo:Surl-7-5 | `PinnedCurlPortClientTalksToSurlOverSocketIoTests.Emit_MainNamespace_IsEchoedByteForByte` |
| SocketIo:Surl-0-1 | `PinnedCurlPortClientTalksToSurlOverSocketIoTests.Emit_OverTls_IsEchoedByteForByte` (`socketios` with `--self-signed`; its listener failing with `CertificateProblem` without a certificate or TLS-SRP has no test: UNCOVERED, BL-2392) |
| SocketIo:SIO-Connect-3, SocketIo:Surl-4-2 | `PinnedCurlPortClientTalksToSurlOverSocketIoTests.Connect_WithoutCredentials_IsRefusedAndNothingIsEchoed` |
| SocketIo:Surl-4-1 | `PinnedCurlPortClientTalksToSurlOverSocketIoTests.Connect_NamespaceThatIsNotServed_IsRefusedAndNothingIsEchoed` |

Every other row is proved by the unit tests its "Covered by" column names, or is marked `n/a` with its reason.
