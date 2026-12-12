using System.Security.Cryptography;
using System.Text;
using Surl.HttpServing;

namespace Surl.Composition;

/// <summary>A request body a test fills with text, for the provider's endpoints.</summary>
internal sealed class OAuth2FakeRequestBody(string text) : IHttpRequestBody
{
    private bool isRead;

    public bool IsAnnounced => !isRead;

    public long? AnnouncedLength => text.Length;

    public bool IsReadable => true;

    public Task<HttpRequestBodyDiscardOutcome> DiscardAsync(IncrementalHash? bodyHash, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public async Task<HttpRequestBodyDiscardOutcome> CopyToAsync(Stream destination, CancellationToken cancellationToken)
    {
        await destination.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
        isRead = true;

        return HttpRequestBodyDiscardOutcome.Discarded;
    }
}
