using Surl.Content;
using Surl.Core;
using Surl.Protocol.Abstractions;
using Surl.WebDav;

namespace Surl.Composition.Stores;

/// <summary>
/// Makes the <c>webdav</c> store follow what other protocols do to the shared content (ADR-0213 decision 6): it subscribes to the
/// instance's event stream for the content store's <c>Deleted</c> and <c>Renamed</c> changes, and <see cref="Drain"/> applies them to
/// the <see cref="WebDavState"/>, dropping or moving the dead properties of the path and of everything under it and dropping its
/// locks. What it changes names the exchange the content change names, so a change another protocol's request caused is tied to
/// that request. A change WebDAV's own request already applied is a no-op, and a path that exists again by the time the change is
/// applied (a <c>COPY</c> or <c>MOVE</c> that deleted its destination first, then wrote it) is left alone, so applying is idempotent.
/// </summary>
/// <remarks>
/// Nothing runs in the background: the change is queued by the stream and applied by <see cref="Drain"/>, which the store runs before
/// each of its own operations, resets and snapshots, and which whatever reads the state for a request calls first.
/// </remarks>
public sealed class WebDavContentFollower : IAsyncDisposable
{
    private readonly WebDavState state;
    private readonly ContentStore content;
    private readonly SurlEventSubscription subscription;
    private readonly Lock gate = new();

    /// <summary>
    /// Subscribes to <paramref name="events"/> from now on.
    /// </summary>
    /// <param name="state">The state the changes are applied to.</param>
    /// <param name="events">The instance's event stream.</param>
    /// <param name="content">The shared content store, asked whether a path still exists.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public WebDavContentFollower(WebDavState state, SurlEventStream events, ContentStore content)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(content);
        this.state = state;
        this.content = content;
        subscription = events.Subscribe(new SurlEventSubscriptionOptions { Filter = IsContentDeleteOrRename });
    }

    /// <summary>
    /// Applies every content deletion and rename published since the last call.
    /// </summary>
    public void Drain()
    {
        lock (gate)
        {
            while (subscription.TryRead(out SurlEvent? surlEvent))
            {
                Apply((StoreChangedEvent)surlEvent!);
            }
        }
    }

    /// <summary>Stops following.</summary>
    /// <returns>A task that ends when the subscription is released.</returns>
    public ValueTask DisposeAsync() => subscription.DisposeAsync();

    private static bool IsContentDeleteOrRename(SurlEvent surlEvent) =>
        surlEvent is StoreChangedEvent changed
        && changed.Store == StoreName.Content
        && (changed.Change == StoreChange.Deleted || changed.Change == StoreChange.Renamed);

    private void Apply(StoreChangedEvent changed)
    {
        if (changed.Change == StoreChange.Deleted)
        {
            DropIfGone(WebDavState.KeyOfPath(changed.Name), changed.ExchangeId);
            return;
        }

        string previous = WebDavState.KeyOfPath(changed.PreviousName!);
        if (!Exists(previous))
        {
            state.MoveProperties(previous, WebDavState.KeyOfPath(changed.Name), changed.ExchangeId);
            state.Locks.DropTree(previous, changed.ExchangeId);
        }
    }

    private void DropIfGone(string key, long? exchangeId)
    {
        if (!Exists(key))
        {
            state.DropTree(key, exchangeId);
        }
    }

    private bool Exists(string key)
    {
        ContentPathMapping mapping = content.MapRequestPathForTheTest(key);
        return mapping.IsMapped && content.GetEntryStatus(mapping) is not null;
    }
}
