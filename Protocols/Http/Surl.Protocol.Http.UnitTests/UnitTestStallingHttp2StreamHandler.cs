namespace Surl.Protocol.Http;

/// <summary>
/// A stream handler that neither reads nor answers its request until the stream's token is
/// cancelled, so a request stream stays open with its body unread for as long as a test needs.
/// </summary>
internal sealed class UnitTestStallingHttp2StreamHandler : IHttp2StreamHandler
{
    public Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken) =>
        Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
}
