using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.Protocol.Http;

namespace Surl.Composition.Stores;

/// <summary>
/// Joins the compression dictionaries of the HTTP server to whole-instance reset, snapshot and restore and describes their
/// operations as data (ADR-0214 decision 8): the <c>compression_dictionaries</c> store, held by an instance that serves
/// <c>http</c>, <c>https</c> or HTTP/3. A test adds and removes dictionary rules while the instance runs, lists them with the
/// hash their files have now and reads each dictionary answer and each miss, all through the generic store operations of every
/// host. The store publishes <c>seeded</c> and <c>removed</c> for the rules, <c>used</c> (the page's path and the encoded bytes)
/// and <c>missed</c> (the page's path, a space and the reason) for the answers, and <c>reset</c> and <c>restored</c>. No event
/// carries a byte of a dictionary or a page. The ADR writes the store's name with a hyphen; a store name is snake_case
/// (<see cref="StoreName"/>), so it is <c>compression_dictionaries</c>.
/// </summary>
public static class CompressionDictionaryStoreRegistration
{
    /// <summary>The store's name, <c>compression_dictionaries</c>.</summary>
    public static StoreName Name { get; } = new("compression_dictionaries");

    private static StoreChangeName Removed { get; } = new("removed");

    private static StoreChangeName Used { get; } = new("used");

    private static StoreChangeName Missed { get; } = new("missed");

    /// <summary>
    /// Describes the operations of <paramref name="rules"/>: <c>add_dictionary</c> and <c>remove_dictionary</c> (seed),
    /// <c>list_dictionaries</c> (list) and <c>read_uses</c> (read).
    /// </summary>
    /// <param name="rules">The dictionary rules the operations run against.</param>
    /// <param name="events">Where a change is published.</param>
    /// <returns>The operations.</returns>
    public static IReadOnlyList<StoreOperation> Operations(CompressionDictionaryRules rules, ISurlEventPublisher events) =>
    [
        new(
            "add_dictionary",
            StoreOperationKind.Seed,
            "Adds a compression dictionary rule: a content-store file served with Use-As-Dictionary and used to answer a request that names its hash; at most 16 rules.",
            [
                new StoreArgument("path", StoreArgumentType.Text, true, "The dictionary file's path in the served content, beginning with a slash, with no *, ?, #, space or control character."),
                new StoreArgument("match", StoreArgumentType.Text, false, "The pathname pattern of the requests the dictionary may compress: literals, * and :name; /* when not given."),
                new StoreArgument("match_dest", StoreArgumentType.Text, false, "A comma list of up to 16 Fetch request destinations the dictionary is limited to; every destination when not given."),
                new StoreArgument("id", StoreArgumentType.Text, false, "The dictionary's identifier, printable ASCII of up to 1024 characters, which a client echoes in Dictionary-ID."),
                new StoreArgument("keep_on_reset", StoreArgumentType.Flag, false, "Whether a reset keeps the rule."),
            ],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => AddDictionary(rules, events, values))),
        new(
            "remove_dictionary",
            StoreOperationKind.Seed,
            "Removes the dictionary rule at a path; the file stays in the content store.",
            [new StoreArgument("path", StoreArgumentType.Text, true, "The dictionary file's path.")],
            (values, _, cancellationToken) => RefuseOrRun(cancellationToken, () => RemoveDictionary(rules, events, values))),
        new(
            "list_dictionaries",
            StoreOperationKind.List,
            "Lists the dictionary rules: path, match, match_dest, id, and the sha256_hex and size of the file now, with no value when the file is missing.",
            [],
            (_, writer, cancellationToken) => WriteDictionariesAsync(rules, writer, cancellationToken)),
        new(
            "read_uses",
            StoreOperationKind.Read,
            "Reads each dictionary answer and each miss, oldest first, the newest 1000: path, dictionary_path, coding, reason, dictionary_id as received, original_bytes and encoded_bytes.",
            [],
            (_, writer, _) => WriteUses(rules, writer)),
    ];

    /// <summary>Builds the store that resets, snapshots and restores <paramref name="rules"/> and publishes the changes made through it and the answers made with it.</summary>
    /// <param name="rules">The instance's dictionary rules, which the composed HTTP servers ask.</param>
    /// <param name="events">Where the store's changes are published.</param>
    /// <returns>The store, which also describes the operations.</returns>
    public static DelegateStoreAdapter For(CompressionDictionaryRules rules, ISurlEventPublisher events)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(events);
        rules.UseRecorded += use => events.Publish(UseChange(use));

        return new DelegateStoreAdapter(
            Name,
            _ =>
            {
                rules.Reset();
                events.Publish(new StoreChangedEvent(Name, StoreChange.Reset, string.Empty, null, null));
                return Task.CompletedTask;
            },
            (_, _) =>
            {
                var (restore, byteCount) = rules.TakeSnapshot();
                return Task.FromResult(new TakenSnapshot(
                    Name,
                    byteCount,
                    _ =>
                    {
                        restore();
                        events.Publish(new StoreChangedEvent(Name, StoreChange.Restored, string.Empty, null, null));
                        return Task.CompletedTask;
                    }));
            })
        {
            Operations = Operations(rules, events),
            Subject = rules,
        };
    }

    private static StoreChangedEvent UseChange(CompressionDictionaryUse use) =>
        use.WasUsed
            ? new StoreChangedEvent(Name, Used, use.Path, use.EncodedBytes, use.ExchangeId)
            : new StoreChangedEvent(Name, Missed, use.Path + " " + use.Reason, null, use.ExchangeId);

    // What the rules refuse is the store's own refusal, in their text; it never carries a byte of a dictionary.
    private static Task RefuseOrRun(CancellationToken cancellationToken, Action run)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            run();
            return Task.CompletedTask;
        }
        catch (Exception refusal) when (refusal is ArgumentException or InvalidOperationException)
        {
            throw new StoreOperationRefusedException(refusal.Message);
        }
    }

    private static void AddDictionary(CompressionDictionaryRules rules, ISurlEventPublisher events, StoreArgumentValues values)
    {
        var path = values.Text("path")!;
        var destinations = values.Text("match_dest") is { } given
            ? given.Split(',', StringSplitOptions.TrimEntries)
            : null;
        if (!CompressionDictionaryRule.TryCreate(path, values.Text("match"), destinations, values.Text("id"), out var rule, out var reason))
        {
            throw new ArgumentException(reason.Replace("match-dest", "match_dest", StringComparison.Ordinal));
        }

        rules.Add(rule!, values.Flag("keep_on_reset"));
        events.Publish(new StoreChangedEvent(Name, StoreChange.Seeded, path, null, null));
    }

    private static void RemoveDictionary(CompressionDictionaryRules rules, ISurlEventPublisher events, StoreArgumentValues values)
    {
        var path = values.Text("path")!;
        if (!rules.Remove(path))
        {
            throw new ArgumentException("path: no dictionary is held at that path.");
        }

        events.Publish(new StoreChangedEvent(Name, Removed, path, null, null));
    }

    private static async Task WriteDictionariesAsync(CompressionDictionaryRules rules, IStoreResultWriter writer, CancellationToken cancellationToken)
    {
        var listings = await rules.ListAsync(cancellationToken);
        writer.BeginList("dictionaries");
        foreach (var listing in listings)
        {
            writer.BeginItem();
            writer.Text("path", listing.Rule.Path);
            writer.Text("match", listing.Rule.Pattern.Text);
            writer.Text("match_dest", string.Join(',', listing.Rule.MatchDestinations));
            writer.Text("id", listing.Rule.Id);
            writer.Text("sha256_hex", listing.Sha256Hex);
            if (listing.Size is { } size)
            {
                writer.Number("size", size);
            }

            writer.Flag("keep_on_reset", listing.KeepOnReset);
            writer.EndItem();
        }

        writer.EndList();
    }

    private static Task WriteUses(CompressionDictionaryRules rules, IStoreResultWriter writer)
    {
        writer.BeginList("uses");
        foreach (var use in rules.Uses)
        {
            writer.BeginItem();
            writer.Text("path", use.Path);
            writer.Text("dictionary_path", use.DictionaryPath);
            writer.Text("coding", use.Coding);
            writer.Text("reason", use.Reason);
            writer.Text("dictionary_id", use.DictionaryId);
            writer.Number("original_bytes", use.OriginalBytes);
            writer.Number("encoded_bytes", use.EncodedBytes);
            writer.EndItem();
        }

        writer.EndList();
        return Task.CompletedTask;
    }
}
