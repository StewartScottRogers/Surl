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
    /// <param name="events">The instance's event stream, where the token endpoint publishes <c>token_bound</c>.</param>
    /// <returns>The requirement, or <see langword="null"/> when <c>--dpop-required</c> was not given.</returns>
    internal static DpopRequirement? Compose(SurlCommandLine commandLine, TimeProvider timeProvider, ISurlEventPublisher? events = null) =>
        commandLine.DpopRequired ? new DpopRequirement(timeProvider, new DpopProofPolicy(), new DpopReplaySet(), events: events) : null;

    /// <summary>
    /// Makes the <c>dpop</c> store (ADR-0223 decision 7, BL-2823; see <see cref="DpopStore"/>), held only by an instance that has the requirement.
    /// </summary>
    /// <param name="requirement">The instance's requirement, whose replay set is forgotten.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store.</returns>
    internal static DelegateStoreAdapter ComposeStore(DpopRequirement requirement, ISurlEventPublisher events) =>
        new DpopStore(requirement, events).ToStore();
}
