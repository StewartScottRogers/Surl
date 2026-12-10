using System.Text;
using Surl.Protocol.Abstractions;

namespace Surl.Composition;

/// <summary>A test-only store a host adds through <c>AdditionalStores</c>: a list of entries, loaded from <c>entries</c> in its folder.</summary>
internal sealed class CalendarTestStore(string name, params string[] dependencies) : ISurlStore
{
    public StoreName Name { get; } = new(name);

    public IReadOnlyList<StoreName> Dependencies { get; } = [.. dependencies.Select(other => new StoreName(other))];

    public IReadOnlyList<StoreName> LoadsAfter => [];

    public IReadOnlyList<StoreAgreement> Agreements => [];

    public string? FolderName => null;

    public List<string> Entries { get; private set; } = [];

    public Task ResetAsync(CancellationToken cancellationToken)
    {
        Entries = [];
        return Task.CompletedTask;
    }

    public Task<StoreSnapshot> TakeSnapshotAsync(long remainingBytes, CancellationToken cancellationToken)
    {
        var taken = Entries.ToList();
        return Task.FromResult(new StoreSnapshot(0, _ =>
        {
            Entries = taken.ToList();
            return Task.CompletedTask;
        }));
    }

    public async Task LoadAsync(StoreLoadContext context, CancellationToken cancellationToken)
    {
        await using var stream = await context.Folder.OpenReadAsync("entries", cancellationToken);
        if (stream is null)
        {
            return;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        Entries = [.. (await reader.ReadToEndAsync(cancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries)];
    }

    public Task SaveAsync(IStoreFolder folder, CancellationToken cancellationToken) => Task.CompletedTask;
}
