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

    public StoreName Name { get; } = name;

    public IReadOnlyList<StoreName> Dependencies { get; } = dependencies;

    public IReadOnlyList<StoreName> LoadsAfter => [];

    public IReadOnlyList<StoreAgreement> Agreements => [];

    public string? FolderName => null;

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

    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
}