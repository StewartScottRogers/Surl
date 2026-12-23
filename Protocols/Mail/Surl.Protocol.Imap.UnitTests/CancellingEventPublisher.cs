using Surl.Protocol.Abstractions;

namespace Surl.Protocol.Imap;

/// <summary>
/// An event publisher that cancels <see cref="Exchange"/> as soon as a change is published, once armed, so a test
/// shuts the exchange down straight after the server has changed the store.
/// </summary>
internal sealed class CancellingEventPublisher : ISurlEventPublisher, IDisposable
{
    public CancellationTokenSource Exchange { get; } = new();

    public bool IsArmed { get; set; }

    public bool IsPublishingBytes => false;

    public void Publish(SurlEvent surlEvent)
    {
        if (IsArmed)
        {
            Exchange.Cancel();
        }
    }

    public void Dispose() => Exchange.Dispose();
}
