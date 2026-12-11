using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// A store was registered or declared in a way the composition refuses (ADR-0200, decisions 3 and 4): the stores
/// depend on each other in a cycle, or a store depends on a name no store registers. It is an
/// <see cref="InvalidOperationException"/>, as <c>ComposedStoreException</c> is, so a host answers both alike.
/// </summary>
public sealed class StoreRegistrationException : InvalidOperationException
{
    /// <summary>Creates the exception for one store.</summary>
    /// <param name="store">The store the refusal is about.</param>
    /// <param name="message">Why, as a sentence.</param>
    internal StoreRegistrationException(StoreName store, string message)
        : base(message)
    {
        Store = store;
    }

    /// <summary>The store the refusal is about: the first store of a cycle, or the store with the unknown dependency.</summary>
    public StoreName Store { get; }
}
