namespace Surl.Protocol.Abstractions;

/// <summary>What a store operation does to the store (ADR-0200, decision 5).</summary>
public enum StoreOperationKind
{
    /// <summary>
    /// Puts data into the store. An implementation never consults the fault plan and publishes <c>Seeded</c>
    /// (ADR-0124, decision 3).
    /// </summary>
    Seed,

    /// <summary>
    /// Reads one thing out of the store. An implementation publishes nothing (ADR-0164, decision 3).
    /// </summary>
    Read,

    /// <summary>
    /// Lists what the store holds. An implementation publishes nothing (ADR-0164, decision 3).
    /// </summary>
    List,
}
