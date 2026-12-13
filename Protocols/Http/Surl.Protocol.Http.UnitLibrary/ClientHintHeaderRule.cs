namespace Surl.Protocol.Http;

/// <summary>
/// One <c>--accept-ch</c> or <c>--critical-ch</c> item: the client hints advertised on the answers to the request paths a
/// pattern matches (ADR-0226 decision 3). The hint names were checked when the item was read; they are written as given.
/// </summary>
/// <param name="PathPattern">
/// <c>*</c> alone for every path, or a pattern starting with <c>/</c> in which each <c>*</c> matches any run of characters,
/// <c>/</c> included; compared case-sensitively with the request path, without its query or fragment.
/// </param>
/// <param name="Hints">The hint names, in the order given.</param>
public sealed record ClientHintHeaderRule(string PathPattern, IReadOnlyList<string> Hints);
