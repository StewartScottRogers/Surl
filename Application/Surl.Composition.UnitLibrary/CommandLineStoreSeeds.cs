using Surl.Cli;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>
/// Applies the <c>--seed</c> items of a command line to a composed instance's stores, in the order given, before any
/// listener binds (ADR-0200 decision 5, BL-2489). Each item runs through <see cref="ComposedStores.RunOperationAsync"/>,
/// which never consults the fault plan; only a <see cref="StoreOperationKind.Seed"/> operation is accepted.
/// </summary>
internal static class CommandLineStoreSeeds
{
    /// <summary>
    /// Checks every seed first, then applies each in order; the first refusal stops it. Nothing is applied when any
    /// seed fails the check, so a start never leaves half its seeds behind.
    /// </summary>
    /// <param name="stores">The composed instance's stores.</param>
    /// <param name="seeds">The seeds from the command line.</param>
    /// <param name="cancellationToken">Cancels before the next seed.</param>
    /// <returns>The refusal line, <c>--seed &lt;store&gt;:&lt;operation&gt;: &lt;reason&gt;</c>, or <see langword="null"/> when every seed is held.</returns>
    public static async Task<string?> ApplyAsync(
        ComposedStores stores, IReadOnlyList<ConfiguredSeed> seeds, CancellationToken cancellationToken)
    {
        var descriptions = stores.DescribeStores();
        var checkedSeeds = new List<(ConfiguredSeed Seed, IReadOnlyDictionary<string, StoreArgumentValue> Arguments)>();
        foreach (var seed in seeds)
        {
            try
            {
                checkedSeeds.Add((seed, CheckedArguments(descriptions, seed)));
            }
            catch (Exception refusal) when (refusal is StoreNotFoundException or StoreArgumentException or StoreOperationRefusedException)
            {
                return RefusalLine(seed, refusal);
            }
        }

        foreach (var (seed, arguments) in checkedSeeds)
        {
            try
            {
                var outcome = new SeedOutcomeWriter();
                await stores.RunOperationAsync(new StoreName(seed.Store), seed.Operation, arguments, outcome, cancellationToken);
                outcome.ThrowIfTheStoreReportedARefusal();
            }
            catch (Exception refusal) when (refusal is StoreArgumentException or StoreOperationRefusedException)
            {
                // An operation judges some arguments only as it runs (the Redis set_key's database and expiry).
                return RefusalLine(seed, refusal);
            }
        }

        return null;
    }

    private static string RefusalLine(ConfiguredSeed seed, Exception refusal) => $"--seed {seed.Store}:{seed.Operation}: {refusal.Message}";

    // Resolves the seed's store and operation in the stores' own words, requires a seed, and types its arguments.
    private static IReadOnlyDictionary<string, StoreArgumentValue> CheckedArguments(IReadOnlyList<StoreDescription> descriptions, ConfiguredSeed seed)
    {
        var store = new StoreName(seed.Store);
        var held = descriptions.FirstOrDefault(description => description.Store == store)
            ?? throw new StoreNotFoundException($"no store named '{seed.Store}' is held by this instance");
        var operation = held.Operations.FirstOrDefault(candidate => candidate.Name == seed.Operation)
            ?? throw new StoreNotFoundException($"the store '{seed.Store}' has no operation '{seed.Operation}'");
        if (operation.Kind != StoreOperationKind.Seed)
        {
            var kind = operation.Kind.ToString().ToLowerInvariant();
            throw new StoreOperationRefusedException($"the operation '{seed.Operation}' of the store '{seed.Store}' is a {kind}, not a seed");
        }

        var repeated = seed.Arguments.GroupBy(argument => argument.Key, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        var given = repeated is null
            ? StoreArgumentValues.Parse(operation, seed.Arguments).Given
            : throw new StoreArgumentException($"argument '{repeated.Key}' is given twice");
        operation.CheckArguments?.Invoke(StoreArgumentValues.Check(operation, given));
        return given;
    }

    // Some seeds report a refusal in their result instead of throwing (a mail recipient that is unknown, a file the
    // content store will not write); at start that is a refusal too.
    internal sealed class SeedOutcomeWriter : IStoreResultWriter
    {
        private readonly Dictionary<string, string?> texts = new(StringComparer.Ordinal);

        public void ThrowIfTheStoreReportedARefusal()
        {
            Refuse("recipient", "deliverable");
            Refuse("delivery", "succeeded");
            Refuse("outcome", "written", "done", "exists");
        }

        public void Text(string name, string? value) => texts[name] = value;

        public void Number(string name, long value)
        {
        }

        public void Flag(string name, bool value)
        {
        }

        public void Bytes(string name, ReadOnlyMemory<byte> value)
        {
        }

        public void BeginList(string name)
        {
        }

        public void BeginItem()
        {
        }

        public void EndItem()
        {
        }

        public void EndList()
        {
        }

        private void Refuse(string member, params string[] accepted)
        {
            if (texts.TryGetValue(member, out var value) && !string.IsNullOrEmpty(value) && !accepted.Contains(value))
            {
                throw new StoreOperationRefusedException($"the store answered {member} '{value}'");
            }
        }
    }
}
