namespace Surl.Composition.Stores;

/// <summary>
/// The most bytes one store read returns (ADR-0200). The store registrations refuse a read past it, and
/// <c>StoreReadLimit.MaxReadBytes</c> in <c>Surl.Composition</c> re-exports it, so the registrations never name the facade.
/// </summary>
internal static class StoreReadLimit
{
    /// <summary>The most bytes a read returns; a larger read is refused, never cut short.</summary>
    public const long MaxReadBytes = 16_777_216;
}
