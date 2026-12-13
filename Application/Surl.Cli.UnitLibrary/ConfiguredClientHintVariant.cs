namespace Surl.Cli;

/// <summary>
/// One <c>--vary</c> item (ADR-0226 decision 6): serve <see cref="File"/> instead of the path's own file when the request's
/// <see cref="Field"/> matches <see cref="ValuePattern"/>. <c>Surl.Composition</c> turns each into the HTTP server's own type.
/// </summary>
/// <param name="PathPattern">The pattern as written: <c>*</c> alone, or one starting with <c>/</c> in which each <c>*</c> matches any run of characters.</param>
/// <param name="Field">The request field, letters, digits and <c>-</c> only, never <c>Authorization</c> or <c>Cookie</c>.</param>
/// <param name="ValuePattern">The value the field must match as a whole, trimmed of spaces and tabs, at most 256 bytes.</param>
/// <param name="File">The content-store path, always with a leading <c>/</c>.</param>
public sealed record ConfiguredClientHintVariant(string PathPattern, string Field, string ValuePattern, string File);
