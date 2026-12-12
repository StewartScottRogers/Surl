namespace Surl.Api;

/// <summary>
/// One Oblivious HTTP relay of <see cref="SurlServerOptions.OhttpRelays"/> (<c>--ohttp-relay</c>, ADR-0215 decision 4): a <c>POST</c> of
/// <c>message/ohttp-req</c> at <see cref="Path"/> is forwarded to the gateway at <see cref="GatewayUrl"/>.
/// </summary>
/// <param name="Path">The absolute path the relay answers at, such as <c>/relay</c>.</param>
/// <param name="GatewayUrl">The gateway's <c>http</c> or <c>https</c> URL with its host, optional port and path, such as <c>http://127.0.0.1:8081/gateway</c>; <c>surl</c> refuses a URL it cannot read.</param>
public sealed record SurlObliviousRelay(string Path, string GatewayUrl);
