using Surl.HttpServing;

namespace Surl.OpenIdProvider;

/// <summary>
/// A request body a test fills with text.
/// </summary>
internal sealed class FakeRequestBody(
    string text,
    bool isAnnounced = true,
    bool isReadable = true,
    HttpRequestBodyDiscardOutcome outcome = HttpRequestBodyDiscardOutcome.Discarded) : IHttpRequestBody
{
    private bool isRead;

    public bool IsAnnounced => isAnnounced && !isRead;

    public long? AnnouncedLength => text.Length;

    public bool IsReadable => isReadable;

    public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(System.Security.Cryptography.IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
    {
        await destination.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text), cancellationToken);
        isRead = true;

        return outcome;
    }
}
