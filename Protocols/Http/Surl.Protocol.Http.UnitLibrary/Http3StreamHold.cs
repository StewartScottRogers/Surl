using Surl.Http3;
using Surl.HttpServing;

namespace Surl.Protocol.Http;

/// <summary>
/// A request body that knows the HTTP/3 request stream its request came on, so a fault rule's delay can end when the
/// client abandons that stream. A body that wraps or replaces another for a request still on that stream carries it on.
/// </summary>
internal interface IHttp3StreamRequestBody : IHttpRequestBody
{
    /// <summary>The request's HTTP/3 stream, or <see langword="null"/> when another HTTP version carried it.</summary>
    Http3RequestStream? Stream { get; }
}

/// <summary>Runs a fault rule's hold so it ends when the client abandons the request's HTTP/3 stream.</summary>
internal static class Http3StreamHold
{
    /// <summary>The HTTP/3 stream <paramref name="body"/> knows of, or <see langword="null"/>.</summary>
    public static Http3RequestStream? StreamOf(IHttpRequestBody body) => (body as IHttp3StreamRequestBody)?.Stream;

    /// <summary>
    /// Runs <paramref name="hold"/>, with a token also cancelled when the client abandons the stream
    /// <paramref name="body"/> knows of (<see cref="Http3RequestStream.UntilClientAbandonsAsync"/>).
    /// </summary>
    /// <typeparam name="T">What the work answers.</typeparam>
    /// <param name="body">The request's body.</param>
    /// <param name="hold">The work, which neither reads nor writes the stream; a login being judged does not belong here.</param>
    /// <param name="cancellationToken">Cuts the work off.</param>
    /// <returns>What <paramref name="hold"/> answered.</returns>
    /// <exception cref="Http3StreamHoldAbandonedException">The client abandoned the stream during the work.</exception>
    public static async Task<T> UntilClientAbandonsAsync<T>(IHttpRequestBody body, Func<CancellationToken, Task<T>> hold, CancellationToken cancellationToken)
    {
        try
        {
            return StreamOf(body) is { } stream
                ? await stream.UntilClientAbandonsAsync(hold, cancellationToken)
                : await hold(cancellationToken);
        }
        catch (OperationCanceledException) when (StreamOf(body) is not null && !cancellationToken.IsCancellationRequested)
        {
            throw new Http3StreamHoldAbandonedException();
        }
    }
}

/// <summary>The client abandoned an HTTP/3 request stream during a fault rule's hold, so the request goes no further.</summary>
internal sealed class Http3StreamHoldAbandonedException() : OperationCanceledException("The client abandoned the stream during a fault rule's hold.");
