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
    /// Applies each seed in order; the first refusal stops it.
    /// </summary>
    /// <param name="stores">The composed instance's stores.</param>
    /// <param name="seeds">The seeds from the command line.</param>
    /// <param name="cancellationToken">Cancels before the next seed.</param>
    /// <returns>The refusal line, <c>--seed &lt;store&gt;:&lt;operation&gt;: &lt;reason&gt;</c>, or <see langword="null"/> when every seed is held.</returns>
    public static async Task<string?> ApplyAsync(
        ComposedStores stores, IReadOnlyList<ConfiguredSeed> seeds, CancellationToken cancellationToken)
    {
        foreach (var seed in seeds)
        {
            try
            {
                await ApplyOneAsync(stores, seed, cancellationToken);
            }
            catch (Exception refusal) when (refusal is StoreNotFoundException or StoreArgumentException or StoreOperationRefusedException)
            {
                return $"--seed {seed.Store}:{seed.Operation}: {refusal.Message}";
            }
        }

        return null;
    }

    private static async Task ApplyOneAsync(ComposedStores stores, ConfiguredSeed seed, CancellationToken cancellationToken)
    {
        var store = new StoreName(seed.Store);
        var operation = stores.DescribeStores()
            .FirstOrDefault(description => description.Store == store)
            ?.Operations.FirstOrDefault(candidate => candidate.Name == seed.Operation);
        if (operation is { Kind: not StoreOperationKind.Seed })
        {
            var kind = operation.Kind.ToString().ToLowerInvariant();
            throw new StoreOperationRefusedException($"the operation '{seed.Operation}' of the store '{seed.Store}' is a {kind}, not a seed");
        }

        // An unknown store or operation is refused, in the stores' own words, by RunOperationAsync itself.
        IReadOnlyDictionary<string, StoreArgumentValue> arguments = operation is null ? new Dictionary<string, StoreArgumentValue>() : TypedArguments(operation, seed.Arguments);
        var outcome = new SeedOutcomeWriter();
        await stores.RunOperationAsync(store, seed.Operation, arguments, outcome, cancellationToken);
        outcome.ThrowIfTheStoreReportedARefusal();
    }

    private static IReadOnlyDictionary<string, StoreArgumentValue> TypedArguments(
        StoreOperation operation, IReadOnlyList<KeyValuePair<string, string>> arguments)
    {
        var repeated = arguments.GroupBy(argument => argument.Key, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        return repeated is null
            ? StoreArgumentValues.Parse(operation, arguments).Given
            : throw new StoreArgumentException($"argument '{repeated.Key}' is given twice");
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
            Refuse("outcome", "written", "done");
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
