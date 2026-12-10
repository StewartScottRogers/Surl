using Surl.Protocol.Abstractions;

namespace Surl.Api;

/// <summary>A test's own store: a list of event titles that snapshots, restores and resets with the built-in stores.</summary>
internal sealed class CalendarStore(StoreName name, params StoreName[] dependencies) : ISurlStore
{
    public CalendarStore()
        : this(new StoreName("calendar"))
    {
    }

    public List<string> Titles { get; private set; } = [];

    /// <summary>Where the store publishes <c>event_added</c>; <see langword="null"/> publishes nothing.</summary>
    public ISurlEventPublisher? Events { get; init; }

    public StoreName Name { get; } = name;

    public IReadOnlyList<StoreName> Dependencies { get; } = dependencies;

    public IReadOnlyList<StoreName> LoadsAfter => [];

    public IReadOnlyList<StoreAgreement> Agreements => [];

    public string? FolderName => null;

    /// <summary>The seed <c>add_event</c> and the list <c>list_events</c>, which a host serves without knowing the store.</summary>
    public IReadOnlyList<StoreOperation> Operations => field ??= [AddEventOperation(), ListEventsOperation()];

    /// <summary>Adds an event and publishes <c>event_added</c>.</summary>
    public void Add(string title)
    {
        Titles.Add(title);
        Events?.Publish(new StoreChangedEvent(Name, new StoreChangeName("event_added"), title, title.Length, null));
    }

    public Task ResetAsync(CancellationToken cancellationToken)
    {
        Titles = [];
        return Task.CompletedTask;
    }

    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var taken = Titles.ToList();
        return Task.FromResult(new StoreSnapshot(taken.Sum(title => title.Length), _ =>
        {
            Titles = taken.ToList();
            return Task.CompletedTask;
        }));
    }

    public Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Thrown by <see cref="SaveAsync"/> when set.</summary>
    public Exception? SaveFailure { get; init; }

    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) =>
        SaveFailure is null ? Task.CompletedTask : Task.FromException(SaveFailure);

    private StoreOperation AddEventOperation() => new(
        "add_event",
        StoreOperationKind.Seed,
        "Adds an event to the calendar.",
        [new StoreArgument("title", StoreArgumentType.Text, true, "The event's title.")],
        (arguments, writer, _) =>
        {
            Add(arguments.Text("title")!);
            writer.Number("count", Titles.Count);
            return Task.CompletedTask;
        });

    private StoreOperation ListEventsOperation() => new(
        "list_events",
        StoreOperationKind.List,
        "Lists the calendar's events.",
        [],
        (_, writer, _) =>
        {
            writer.BeginList("events");
            foreach (var title in Titles)
            {
                writer.BeginItem();
                writer.Text("title", title);
                writer.EndItem();
            }

            writer.EndList();
            return Task.CompletedTask;
        });
}
