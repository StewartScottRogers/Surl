namespace Surl.Protocol.Abstractions;

/// <summary>Thrown by a store operation when the store itself refuses it, for example over a quota (ADR-0200, decision 5).</summary>
/// <param name="message">The store's own refusal text.</param>
public sealed class StoreOperationRefusedException(string message) : InvalidOperationException(message);
