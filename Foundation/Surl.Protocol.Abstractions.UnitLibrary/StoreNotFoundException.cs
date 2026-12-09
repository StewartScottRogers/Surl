namespace Surl.Protocol.Abstractions;

/// <summary>Thrown when no store, or no operation of a store, has the name asked for (ADR-0200, decision 5).</summary>
/// <param name="message">
/// <c>no store named 'calendar' is held by this instance</c> or <c>the store 'calendar' has no operation 'nope'</c>.
/// </param>
public sealed class StoreNotFoundException(string message) : Exception(message);
