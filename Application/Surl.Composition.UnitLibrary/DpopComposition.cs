using Surl.Cli;
using Surl.Composition.Stores;
using Surl.Dpop;
using Surl.Jose;
using Surl.Output;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition;

/// <summary>
/// Composes <c>--dpop-required</c> and the options that shape it (ADR-0223 decision 2): the one requirement the HTTP/1.x, HTTP/2 and HTTP/3 servers share, so
/// one replay set remembers every <c>jti</c> whichever protocol carried the proof. It only tightens what a token needs; only <c>--dpop-seed</c> writes a warning.
/// </summary>
internal static class DpopComposition
{
    /// <summary>The start-up warning of <c>--dpop-seed</c>, a constant.</summary>
    internal const string SeedWarning = "surl: warning: --dpop-seed makes the DPoP nonces predictable";

    /// <summary>
    /// Makes the requirement over the instance's clock: the algorithms and <c>iat</c> window the options name (ES256, PS256 and RS256 and 300 seconds by default),
    /// a fresh replay set, the thumbprints of <c>--dpop-bind</c>, and a nonce source with <c>--dpop-nonce</c> (seeded by <c>--dpop-seed</c>).
    /// </summary>
    /// <param name="commandLine">The command line, read and checked by the parser.</param>
    /// <param name="timeProvider">The clock proofs and nonces are judged against.</param>
    /// <param name="events">The instance's event stream, where the token endpoint publishes <c>token_bound</c>.</param>
    /// <returns>The requirement, or <see langword="null"/> when <c>--dpop-required</c> was not given.</returns>
    internal static DpopRequirement? Compose(SurlCommandLine commandLine, TimeProvider timeProvider, ISurlEventPublisher? events = null) =>
        commandLine.DpopRequired
            ? new DpopRequirement(timeProvider, ComposePolicy(commandLine), new DpopReplaySet(), ComposeNonces(commandLine, timeProvider), commandLine.DpopBind, events)
            : null;

    /// <summary>Writes the <c>--dpop-seed</c> warning from the info level up.</summary>
    /// <param name="commandLine">The command line.</param>
    /// <param name="log">Where the start-up warnings go.</param>
    internal static void WriteLooseningWarning(SurlCommandLine commandLine, TextWriter log)
    {
        if (commandLine.DpopSeed is not null && commandLine.LogLevel >= LogLevel.Info)
        {
            log.WriteLine(SeedWarning);
        }
    }

    /// <summary>
    /// Makes the <c>dpop</c> store (ADR-0223 decision 7, BL-2823; see <see cref="DpopStore"/>), held only by an instance that has the requirement.
    /// </summary>
    /// <param name="requirement">The instance's requirement, whose replay set is forgotten.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store.</returns>
    internal static DelegateStoreAdapter ComposeStore(DpopRequirement requirement, ISurlEventPublisher events) =>
        new DpopStore(requirement, events).ToStore();

    private static DpopProofPolicy ComposePolicy(SurlCommandLine commandLine) =>
        new(
            commandLine.DpopAlgorithms.Count == 0 ? null : [.. commandLine.DpopAlgorithms.Select(ReadAlgorithm)],
            commandLine.DpopIatWindowSeconds ?? DpopProofPolicy.DefaultIatWindowSeconds);

    private static JwsAlgorithm ReadAlgorithm(string name)
    {
        JwsAlgorithms.TryParse(name, out var algorithm);

        return algorithm;
    }

    private static DpopNonceSource? ComposeNonces(SurlCommandLine commandLine, TimeProvider timeProvider) =>
        commandLine.DpopNonce
            ? new DpopNonceSource(
                commandLine.DpopSeed is { } seed ? new SeededDpopRandom(seed) : new CryptographicDpopRandom(),
                timeProvider,
                commandLine.DpopNonceLifetimeSeconds ?? 300)
            : null;
}
