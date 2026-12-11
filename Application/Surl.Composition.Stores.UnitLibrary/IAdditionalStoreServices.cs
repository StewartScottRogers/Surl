using Surl.Authentication;
using Surl.Protocol.Abstractions;

namespace Surl.Composition.Stores;

/// <summary>
/// What an <see cref="AdditionalStore"/>'s factory is given: the stores composed so far, the policy logins are judged by,
/// the one clock and the instance's event stream. <c>Surl.Composition</c>'s <c>ComposedProtocolServices</c> implements it,
/// so the stores do not reference the composition that serves them (ADR-0206 decision 8).
/// </summary>
public interface IAdditionalStoreServices
{
    /// <summary>Gets the policy every login is judged by.</summary>
    AuthenticationPolicy AuthenticationPolicy { get; }

    /// <summary>Gets the one clock.</summary>
    TimeProvider TimeProvider { get; }

    /// <summary>Gets the instance's event stream.</summary>
    ISurlEventPublisher Events { get; }

    /// <summary>Finds the one registered store whose instance is a <typeparamref name="T"/> (ADR-0200, decision 4).</summary>
    /// <typeparam name="T">The type of the store, or of the domain object a built-in registration returns.</typeparam>
    /// <returns>The matching store.</returns>
    /// <exception cref="InvalidOperationException">No registered store is a <typeparamref name="T"/>, or several are.</exception>
    T GetStore<T>()
        where T : class;
}
