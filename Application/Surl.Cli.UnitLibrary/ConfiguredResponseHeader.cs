namespace Surl.Cli;

/// <summary>
/// One <c>--add-header</c> item (ADR-0209 decision 2): a response field and the request paths whose answers carry it.
/// <c>Surl.Composition</c> turns each into the HTTP server's own type.
/// </summary>
/// <param name="PathPattern"><c>*</c> alone, or a pattern starting with <c>/</c> in which each <c>*</c> matches any run of characters.</param>
/// <param name="Name">The field name, letters, digits and <c>-</c> only, never a reserved field.</param>
/// <param name="Value">The field value, one line, trimmed of surrounding spaces and tabs.</param>
public sealed record ConfiguredResponseHeader(string PathPattern, string Name, string Value);
