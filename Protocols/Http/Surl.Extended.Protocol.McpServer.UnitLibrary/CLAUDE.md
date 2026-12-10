# Surl.Extended.Protocol.McpServer.UnitLibrary

An extended server (ADR-0083): it will answer the `mcp`, `mcps` and `mcp+stdio` schemes the Curl
port adds, which upstream curl does not have. ADR-0111 decides how. It is judged by the MCP
specification (revision 2025-06-18 and the two before it), never by the Curl port's output, and its
unit tests replay messages written by hand from that specification's examples.

It references `Surl.Protocol.Abstractions`, the shared MCP core `Surl.McpServing` (ADR-0103), `Surl.HttpServing` and
`Surl.Content` (the tools' files, ADR-0111 decision 1).
JSON-RPC 2.0 parsing and writing, the lifecycle, version negotiation and the error codes are the
core's; never write them here.

What is here so far is the lifecycle (BL-464, ADR-0111 decisions 1, 3 and 7):

- `McpServerIdentity` is this server's `serverInfo` (`surl`, `Surl MCP server`, surl's version
  given by the host) and its `instructions`.
- `McpServerSession` is one transport-independent session: it gives the core that identity and the
  server's registry, and the core answers `initialize`, `notifications/initialized`, `ping`, refuses
  requests before `initialize`, and writes the JSON-RPC errors. `CreateOptions` makes the options
  every session of the server shares, with `--max-message` as the message limit.

The tools (BL-465, ADR-0111 decision 2): `McpServerTools.CreateRegistry(store, caller, maximumMessageBytes)`
builds the registry one session serves, so every file operation runs as that session's `ContentCaller`. In
`tools/list` order: `McpListDirectoryTool` (`list_directory`, only under `--list-directories`; at most 1000
entries, then `...` and `is_truncated`), `McpReadFileTool` (`read_file`: well-formed UTF-8 as one text
block, anything else as one embedded resource `file:///<path>`, `application/octet-stream`; a file whose
length, escaped text or base64 passes the message limit is refused), `McpWriteFileTool` (`write_file`, only
under `--allow-uploads`; exactly one of `text` and `base64`, written through `ContentStore.WriteUploadAsync`)
and `McpEchoTool` (`echo`). `McpToolPath` drops one leading `/` and percent-encodes each segment, so the
content store sees exactly the characters given and applies its own refusals. Every failure inside a tool is
an `isError` result with a fixed `McpToolFailureText`; argument errors and unknown tools are the core's
`-32602`. A dot-file or a share the caller may not read is answered `no such file or folder`, as the content
store answers it as absent.

Streamable HTTP (BL-466, ADR-0111 decisions 4, 6 and 7), on `Surl.HttpServing`'s `Http1ConnectionServer`:

- `McpProtocolServer` (schemes `mcp` and `mcps`) takes the content store, the `IAuthenticationPolicy`, surl's
  version, a `TimeProvider`, a `RandomNumberGenerator` for session IDs and the authorization server's client IDs,
  codes and tokens, and the listen URL's path (`ListenUrl` carries none, so the host passes it; empty or `/` is
  `/mcp`).
- `McpHttpRequestAnswerer` answers each request in decision 4.2's order: path (the endpoint,
  `/.well-known/oauth-protected-resource<endpoint>` served by `McpProtectedResourceMetadata`, or an authorization
  server path, below), `Origin` (`McpOriginCheck`), the login (`Bearer` only; a live token the authorization server
  issued for this resource logs in as its account, any other is judged by the policy's session; a refusal is `401`
  with `resource_metadata`, plus `error="invalid_token"` when a token was sent), the method (`GET` and others `405 Allow: POST, DELETE`),
  `Accept` (`McpAcceptField`) and `Content-Type`, the body (`McpMessageBuffer`, bounded by `--max-message`:
  `413` and close), then the session and `MCP-Protocol-Version`.
- `McpHttpSessionTable` issues `Mcp-Session-Id` (32 random bytes, base64url) once the core answers
  `initialize`, binds it to the login, expires it after 30 idle minutes and holds at most 1000 (`503
  Retry-After: 60` past that). `McpHttpSession` runs at most 16 requests at once, cancels on
  `notifications/cancelled` and on `DELETE`.
- `tools/call` is answered as `text/event-stream` (`McpEventStream`); every other request as
  `application/json`. The head goes out at once as an `HttpAnswerBody.Streamed` answer, chunked by
  `Surl.HttpServing`; while the call runs, a `: keep-alive` comment and blank line every 15 seconds on the
  injected `TimeProvider`, then the one `data:` event; a cancelled call ends the stream with no event
  (decision 4.3, BL-777).

The OAuth 2.1 authorization server (BL-722, ADR-0111 decisions 6.3 and 6.4), at the issuer
`<scheme>://<authority>`. Every answer is written by `McpHttpAnswerWriter`; `McpHttpFields` reads header fields.

- `McpOAuthJson` writes the RFC 8414 document (`/.well-known/oauth-authorization-server`), registrations, token
  responses and error objects, and names the paths.
- `McpClientRegistrationEndpoint` (`POST /register`, RFC 7591) registers public clients whose redirect URIs pass
  `McpRedirectUri` (`https` or loopback `http`, no fragment).
- `McpAuthorizeEndpoint` (`GET /authorize`) checks the client and redirect URI (`400`, never redirected), then
  `response_type`, PKCE `S256` (`McpPkce`) and `resource`, then the owner's HTTP Basic login, and redirects the code.
- `McpTokenEndpoint` (`POST /token`, form body read by `McpOAuthForm`) serves `authorization_code`,
  `refresh_token` (rotated) and `client_credentials`.
- `McpPasswordCheck` checks every password through `IAuthenticationPolicy.CheckPasswordLoginAsync`, never the HTTP
  session, whose methods on an MCP server are Bearer only.
- `McpAuthorizationGrants` holds clients, codes (10 minutes, used once), access tokens (1 hour) and refresh tokens
  (24 hours) in memory, each in an `McpExpiringTable` of at most 1000 live entries keyed by 32 random bytes,
  base64url. An access token is accepted only at the resource (RFC 8707) it was issued for.

stdio (BL-467, ADR-0111 decision 5's library half): `McpStdioSession.RunAsync(input, output, store, surlVersion,
maximumMessageBytes, cancellationToken)` serves one session over the stream pair it is given through the core's
`McpStreamSession` (newline framing, the line limit, cancellation and ending on a closed input are the core's), with
this server's identity and tools run as the anonymous caller on scheme `mcp+stdio`. It never touches `Console`.

`surl mcp+stdio:` binds `McpStdioSession` to surl's standard streams (BL-979, `Surl.Composition`'s `McpStdioComposition`).

**Chosen-error fault** (ADR-0144, BL-835): `McpHttpRequestAnswerer` offers every JSON-RPC request inside a session
to `McpRequestFaults` before the core, with `account` the login, `path` the endpoint path and `command` the tool's
`name` for `tools/call`, the method otherwise. A matching `error` rule whose reply is `<code> <message>` is answered
with the core's `JsonRpcResponseWriter.WriteError`, in the request's usual media type, publishing
`FaultAppliedEvent`; `initialize`, notifications and responses are never offered. `Surl.McpServing` is untouched.

**Command-stage delay and drop** (ADR-0144 amendment 1, BL-943): `McpRequestFaults.ApplyAsync` asks the plan before anything is written. A `delay` rule holds the whole answer; a `drop` rule answers with an `HttpAnswer` whose `DropsExchange` is set, so nothing is written and the connection is aborted.

Reset and accounts (BL-1233, ADR-0167 decisions 2 and 4): `McpProtocolServer.ResetOAuthAndSessions` clears every client, code, access token and refresh token (`McpAuthorizationGrants.Clear`) and ends every HTTP session (`McpHttpSessionTable.EndAll`), so an earlier token is judged as none and an earlier `Mcp-Session-Id` is answered `404`; an earlier client ID is an unknown client, as any other unknown ID is (`400 invalid_request` from `/authorize`, `invalid_grant` for its codes and refresh tokens). `McpAuthorizationGrants` takes the `IAuthenticationPolicy` and asks `HonoursTokenIssuedTo` on each use of an access or refresh token (ADR-0167 Amendment 3; BL-2020): `AccountOf` and `RedeemRefreshToken` refuse a token the policy no longer honours, by default a removed account's. A refused access token then falls to the policy's own judgement (`401`); a refused refresh token is consumed and answered `400 invalid_grant`; a session is reached only through a login, so it is refused with its token. The policy may honour a token of a name `NamesAccount` does not match, such as a directory user's. Redeeming an authorization code asks nothing.

- `write_file` under an out-of-space fault rule (`ContentCaller.RefusedByFaultRuleId` set; BL-2566, ADR-0129 amendment 3) is the tool error `no space left on the store` (`McpToolFailureText.NoSpaceLeftOnTheStore`), not the `--max-filesize` text.
