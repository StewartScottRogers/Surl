# Surl.McpServing.UnitLibrary

A horizontal library: the transport-independent MCP core
([ADR-0103](../../../Documentation/Planning/Decisions/ADR-0103-surl-mcp-its-tools-and-the-mcp-core-it-shares-with-the-extended-mcp-server.md)
decision 1), shared by the `Surl.Mcp` host (`Application/Surl.Mcp.UnitLibrary`) and the extended
MCP server `Surl.Extended.Protocol.McpServer`, so the two never drift.

What it holds, all in namespace `Surl.McpServing`, every type `public`:

- JSON-RPC 2.0 messages: `JsonRpcMessageParser` reads one message into a `JsonRpcRequest`,
  `JsonRpcNotification`, `JsonRpcClientResponse` (ignored) or `JsonRpcInvalidMessage`;
  `JsonRpcResponseWriter` writes a response as one line of UTF-8 JSON with `Utf8JsonWriter`;
  `JsonRpcRequestId` echoes an id byte for byte; `JsonRpcError` and `JsonRpcErrorCodes` are ADR-0103's
  error table.
- The MCP lifecycle: `McpRequestDispatcher.AnswerAsync` answers one session's messages, one message per
  call - `initialize` with version negotiation (`McpProtocolVersions`: `2025-06-18`, `2025-03-26`,
  `2024-11-05`; any other is answered `2025-06-18`), `ping`, `notifications/initialized`, refusal of
  requests before `initialize`, a second `initialize`, unknown methods, and the message limit.
  `McpSessionOptions` carries the caller's `McpServerInfo`, instructions, message limit (4 MiB by
  default) and list page size (100 by default).
- Tools: `McpServerRegistry.AddTool` adds one `McpTool` (name, title, description, hand-written input
  schema JSON, async handler) per call, refusing a duplicate name or a schema `McpToolInputSchema` cannot
  check (it supports exactly ADR-0103's JSON Schema subset). The `initialize` result advertises `tools`
  only once a tool is added. `McpToolMethods` answers `tools/list` paged by `McpListCursor` (the next
  offset as decimal text, base64url without padding; a bad cursor is `-32602 Invalid params: cursor`) and
  `tools/call`: arguments are checked before the handler runs (`-32602` naming the first failing path),
  the handler's `McpToolResult` is written as `content`/`structuredContent`/`isError` - its text blocks,
  then its `McpEmbeddedResource` blocks (`{"type":"resource","resource":{"uri","mimeType","blob"}}`, the
  bytes base64) - an
  `McpToolFailureException` becomes `isError: true`, any other exception `-32603 Internal error` (its method, tool
  name, exception type and message go to `McpSessionOptions.HandlerFailureReporter` when the host gave one, never
  to the client; `Surl.Mcp` writes each to standard error as `surl-mcp: ...`, BL-2531), and a
  handler cancelled through its token gets no response.
  A host may give `McpSessionOptions` a refusal asked before each handler (its text is the `isError` result) and
  a time limit on a `TimeProvider`: past it the handler's token is cancelled, the call is answered `isError` and
  the handler is left behind (ADR-0257). Both are off unless set.
- Resources: `McpServerRegistry.AddResources` adds every `McpResource` (uri, name, title, description,
  mimeType) one `IMcpResourceProvider` lists, reading its list once; a URI already registered or listed
  twice throws `ArgumentException` and none of that provider's resources is added. The `initialize` result
  advertises `resources` (`{"subscribe":false,"listChanged":false}`) only once a resource is added.
  `McpResourceMethods` answers `resources/list` paged exactly as `tools/list` is, and `resources/read`
  with one `contents` entry (`uri`, `name`, `title`, `mimeType`, `text`; `title` only for `2025-06-18`).
  Missing `uri` is `-32602 Invalid params: uri`; an unregistered URI, or a provider answering null, is
  `-32002 Resource not found` with `data.uri` (only once a resource is added: with none, `resources/list` and `resources/read` are `-32601` unknown methods, as no `resources` capability is advertised); a provider that throws is `-32603` (reported with its URI as a tool failure is), and one cancelled
  through its token gets no response. Resource templates and subscriptions are not served.
- The stdio session: `McpStreamSession.RunAsync(input, output, registry, options, token)` serves one
  session over a stream pair. `McpInputLineReader` reads newline-delimited messages (a trailing `\r` is
  dropped, an empty line skipped, an unterminated last line answered, a line over the limit read to its
  newline and discarded, then answered `-32600` `Invalid Request: the message is longer than <limit> bytes`
  carrying the message's own `id`: `McpDiscardedRequestIdScanner` scans the bytes the reader discards
  for a top-level `id` member, first or last, keeping at most 256 bytes of it and nothing else, and the
  `id` is null only when none can be read - absent, only nested, not a string or number, malformed, over
  256 bytes; ADR-0103 amendment 1). A line is held in one array, so the longest message the session accepts
  is the limit or `Array.MaxLength - 1` (2147483590), whichever is less, and `<limit>` in that refusal is the
  one that applied, so a limit of `int.MaxValue` discards a longer line the same way (ADR-0103 amendment 8).
  Each response is written as one line
  ending in `\n`, a whole line per write behind one lock, flushed. Up to `MaximumConcurrentRequests` (16)
  requests run at once; a slot is taken before each message is read, so the 17th waits unread.
  `notifications/cancelled` cancels the named request's token (a string id and a number id never match);
  a cancelled request's response is never written. The session returns when the input ends or the token
  is cancelled, after cancelling the running handlers and waiting for them; a failed read or a failed
  write of a running answer is thrown once they have ended.

It **references nothing** - its row in `ProtocolIsolationTests.HorizontalLibraries` is empty. It takes
bytes and `JsonElement`s, constructs no socket and never touches `Console`. JSON goes through
`System.Text.Json`'s `JsonDocument` and `Utf8JsonWriter` only: no reflection, native AOT safe.

Its tests replay the MCP specification's own examples (revision 2025-06-18, "Base Protocol > Lifecycle")
and the JSON-RPC 2.0 specification's error codes, never the Curl port (ADR-0003).
