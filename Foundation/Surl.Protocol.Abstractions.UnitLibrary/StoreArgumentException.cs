namespace Surl.Protocol.Abstractions;

/// <summary>Thrown when the arguments given for a store operation do not fit it (ADR-0200, decision 5).</summary>
/// <param name="message">
/// <c>missing required argument 'title'</c>, <c>argument 'count' must be an integer</c> (<c>a flag</c>, <c>text</c>
/// and <c>bytes</c> likewise) or <c>unknown argument 'x'</c>.
/// </param>
public sealed class StoreArgumentException(string message) : ArgumentException(message);
