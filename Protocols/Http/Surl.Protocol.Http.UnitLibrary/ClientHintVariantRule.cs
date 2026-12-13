namespace Surl.Protocol.Http;

/// <summary>
/// One <c>--vary</c> item: serve <see cref="File"/> instead of the path's own file when the request's <see cref="Field"/>
/// matches <see cref="ValuePattern"/> (ADR-0226 decision 6).
/// </summary>
/// <param name="PathPattern">
/// <c>*</c> alone for every path, or a pattern starting with <c>/</c> in which each <c>*</c> matches any run of characters,
/// <c>/</c> included; compared case-sensitively with the request path, without its query or fragment.
/// </param>
/// <param name="Field">The request field the rule reads, compared without case.</param>
/// <param name="ValuePattern">What the field's value must match as a whole, case-sensitively; each <c>*</c> matches any run of characters.</param>
/// <param name="File">The content-store path served when the rule is chosen.</param>
public sealed record ClientHintVariantRule(string PathPattern, string Field, string ValuePattern, string File);
