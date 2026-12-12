using Surl.Content;

namespace Surl.WebDav;

/// <summary>
/// What the HTTP server hands the WebDAV library for one request: the few parts it reads, so the
/// library never sees an HTTP version (ADR-0213 decision 1).
/// </summary>
/// <param name="RequestPath">The path component of the request target, still percent-encoded, as
/// <see cref="ContentStore.MapRequestPathForCaller(string, ContentCaller)"/> takes it.</param>
/// <param name="DepthField">The value of the <c>Depth</c> field, or <see langword="null"/> when the request has none.</param>
/// <param name="Body">The request body bytes; empty when there is none.</param>
/// <param name="Caller">Who asks, on which scheme and in which exchange.</param>
/// <param name="IfField">The value of the <c>If</c> field (RFC 4918 section 10.4), or <see langword="null"/> when there is none.</param>
/// <param name="LockTokenField">The value of the <c>Lock-Token</c> field (section 10.5), or <see langword="null"/>.</param>
/// <param name="TimeoutField">The value of the <c>Timeout</c> field (section 10.7), or <see langword="null"/>.</param>
/// <param name="DestinationField">The value of the <c>Destination</c> field (section 10.3), or <see langword="null"/>.</param>
/// <param name="OverwriteField">The value of the <c>Overwrite</c> field (section 10.6), or <see langword="null"/>.</param>
/// <param name="HostField">The authority the request was sent to (the <c>Host</c> field or HTTP/2 <c>:authority</c>), which a
/// <c>Destination</c> that names a host must match; or <see langword="null"/>.</param>
public sealed record WebDavRequest(
    string RequestPath,
    string? DepthField,
    byte[] Body,
    ContentCaller Caller,
    string? IfField = null,
    string? LockTokenField = null,
    string? TimeoutField = null,
    string? DestinationField = null,
    string? OverwriteField = null,
    string? HostField = null);
