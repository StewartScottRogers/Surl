using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Dpop;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--dpop-required</c> (ADR-0223 decision 2): the one requirement the HTTP/1.x, HTTP/2 and HTTP/3 servers share, so
/// one replay set remembers every <c>jti</c> whichever protocol carried the proof. It only tightens what a token needs, so it writes no warning.
/// </summary>
internal static class DpopComposition
{
    /// <summary>Makes the requirement over the instance's clock: the default algorithms, the default <c>iat</c> window, a fresh replay set and no nonces.</summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="timeProvider">The clock proofs are judged against.</param>
    /// <returns>The requirement, or <see langword="null"/> when <c>--dpop-required</c> was not given.</returns>
    internal static DpopRequirement? Compose(SurlCommandLine commandLine, TimeProvider timeProvider) =>
        commandLine.DpopRequired ? new DpopRequirement(timeProvider, new DpopProofPolicy(), new DpopReplaySet()) : null;

    /// <summary>
    /// Makes the <c>dpop</c> store (ADR-0223 decision 7, so far only its reset): a whole-instance reset, and a restore, forget every
    /// remembered <c>jti</c>, so a test replays a proof it sent before. A snapshot holds 0 bytes; the store's operations, its events and
    /// keeping the set in a snapshot are BL-2823's. Held only by an instance that has the requirement.
    /// </summary>
    /// <param name="requirement">The instance's requirement, whose replay set is forgotten.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store.</returns>
    internal static DelegateStoreAdapter ComposeStore(DpopRequirement requirement, ISurlEventPublisher events)
    {
        var name = new StoreName("dpop");
        Task Forget(StoreChange change)
        {
            requirement.ReplaySet.Clear();
            events.Publish(new StoreChangedEvent(name, change, name.Text, null, null));

            return Task.CompletedTask;
        }

        return new DelegateStoreAdapter(
            name,
            _ => Forget(StoreChange.Reset),
            (_, _) => Task.FromResult(new TakenSnapshot(name, 0, _ => Forget(StoreChange.Restored))))
        {
            Subject = requirement.ReplaySet,
        };
    }
}
