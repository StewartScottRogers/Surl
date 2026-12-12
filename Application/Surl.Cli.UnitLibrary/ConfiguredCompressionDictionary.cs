namespace Surl.Cli;

/// <summary>
/// One <c>--compression-dictionary</c> item (ADR-0214 decision 2): the path of a content-store file served as a compression
/// dictionary and the optional <c>match</c>, <c>match-dest</c> and <c>id</c> of its <c>Use-As-Dictionary</c> field, as the
/// command line wrote them (percent-encoded <c>;</c>, <c>=</c> and <c>%</c> already decoded). <c>Surl.Composition</c> makes the
/// rule from it and refuses what the rule refuses.
/// </summary>
/// <param name="Path">The dictionary's path in the served content, as written.</param>
/// <param name="Match">The <c>match</c> pattern, or <see langword="null"/> when none was given (the whole site).</param>
/// <param name="MatchDestinations">The <c>match-dest</c> destinations, in order; empty when none was given.</param>
/// <param name="Id">The <c>id</c>, or <see langword="null"/> when none was given.</param>
public sealed record ConfiguredCompressionDictionary(string Path, string? Match, IReadOnlyList<string> MatchDestinations, string? Id);
