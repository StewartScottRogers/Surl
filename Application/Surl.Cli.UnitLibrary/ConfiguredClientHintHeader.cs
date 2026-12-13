namespace Surl.Cli;

/// <summary>
/// One <c>--accept-ch</c> or <c>--critical-ch</c> item (ADR-0226 decision 3): the client hints advertised on the answers to the
/// request paths a pattern matches. <c>Surl.Composition</c> turns each into the HTTP server's own type.
/// </summary>
/// <param name="PathPattern">The pattern as written: <c>*</c> alone, or one starting with <c>/</c> in which each <c>*</c> matches any run of characters.</param>
/// <param name="Hints">One to 32 hint names, each letters, digits and <c>-</c> only, a repeat (without case) dropped, the first spelling kept.</param>
public sealed record ConfiguredClientHintHeader(string PathPattern, IReadOnlyList<string> Hints);
