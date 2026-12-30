using Surl.Http2;
using Surl.Protocol.Abstractions;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>
/// The gRPC server on one HTTP/2 connection (PROTOCOL-HTTP2; ADR-0116 decisions 0 and 2 to 8): judges
/// each request stream's headers, then serves the call with the named <see cref="GrpcMethod" /> within
/// its deadline, and ends it with a <c>grpc-status</c>.
/// </summary>
/// <remarks>
/// <para>
/// A <c>:method</c> other than <c>POST</c> is HTTP <c>405</c> with <c>allow: POST</c>, and a
/// <c>content-type</c> not beginning <c>application/grpc</c> is HTTP <c>415</c>; neither carries a
/// <c>grpc-status</c>. The rest are gRPC calls, judged in this order, the first failure answered as
/// Trailers-Only: the subtype (<c>application/grpc</c> or <c>application/grpc+proto</c>, parameters
/// ignored; a gRPC-Web <c>content-type</c> is read by <see cref="GrpcWebProfile" /> and its calls are served
/// the same way, answered with a trailers frame in the body and needing no <c>te</c>), <c>te: trailers</c>, authentication through the connection's
/// <see cref="IHttpAuthenticationSession" /> (only Basic and Bearer are shown to it), <c>grpc-timeout</c>,
/// <c>grpc-encoding</c>, then the service and method <c>:path</c> names.
/// </para>
/// <para>
/// The deadline starts once the headers are judged; when it passes the call ends
/// <c>DEADLINE_EXCEEDED</c>. A failure the method throws ends it with
/// <see cref="GrpcStatus.FromException" />'s status, an unexpected one logged. A client that resets
/// the stream or closes the connection first gets nothing more, and the log says <c>CANCELLED</c>; a
/// fault rule's delay being held ends then too. A login once being judged ends only with the exchange, so
/// resetting a stream never cuts a failed login's refusal delay short.
/// A call still open when the exchange is cancelled - shutdown, <c>--idle-timeout</c> or
/// <c>--max-time</c> - ends <see cref="GrpcStatus.ServerShuttingDown" /> (<c>UNAVAILABLE</c>), or
/// <c>RST_STREAM</c> <c>CANCEL</c> when a reply was cut off mid-write, before the connection's
/// <c>GOAWAY</c> (ADR-0116 decision 4 and amendment 1).
/// </para>
/// <para>
/// A size limit's refusal (<see cref="GrpcStatus.IsSizeLimitRefusal" />) has one second to be written
/// (<see cref="Http2RequestStream.TryWriteLimitRefusalAsync" />); given up on, it is noted and the
/// whole connection is closed, never aborted (ADR-0006, amendment 7). No other status has a write
/// deadline here, a fault rule's chosen <c>RESOURCE_EXHAUSTED</c> included.
/// </para>
/// </remarks>
public sealed class GrpcStreamHandler : IHttp2StreamHandler
{
    private const string GrpcMediaType = "application/grpc";
    private const string GrpcProtoMediaType = "application/grpc+proto";

    private readonly Dictionary<string, GrpcService> services;
    private readonly GrpcScriptedMethods? scriptedMethods;
    private readonly IHttpAuthenticationSession authentication;
    private readonly ExchangeContext context;
    private readonly int maximumMessageLength;
    private readonly long maximumCallLength;

    /// <summary>
    /// Creates the gRPC server for one connection.
    /// </summary>
    /// <param name="services">The services served, each name once.</param>
    /// <param name="authentication">The connection's authentication session (ADR-0032 section 6).</param>
    /// <param name="context">The exchange: its clock, log and limits (<c>--max-message</c>, <c>--max-filesize</c>; 0 is no limit).</param>
    /// <param name="scriptedMethods">The methods a test scripted, asked before <paramref name="services"/> (ADR-0116 amendment 3); none when null.</param>
    public GrpcStreamHandler(IEnumerable<GrpcService> services, IHttpAuthenticationSession authentication, ExchangeContext context, GrpcScriptedMethods? scriptedMethods = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(authentication);
        ArgumentNullException.ThrowIfNull(context);
        this.services = services.ToDictionary(service => service.Name, StringComparer.Ordinal);
        this.authentication = authentication;
        this.scriptedMethods = scriptedMethods;
        this.context = context;
        var maxMessage = context.Limits.MaxMessageBytes;
        maximumMessageLength = maxMessage is 0 or > int.MaxValue ? int.MaxValue : (int)maxMessage;
        maximumCallLength = context.Limits.MaxUploadBytes is 0 ? long.MaxValue : context.Limits.MaxUploadBytes;
    }

    /// <summary>
    /// Answers the request on <paramref name="stream" /> as the remarks say.
    /// </summary>
    /// <param name="stream">The request stream.</param>
    /// <param name="cancellationToken">Cancelled when the client resets the stream or the connection ends.</param>
    /// <returns>A task that completes when the stream is answered.</returns>
    public async Task ServeStreamAsync(Http2RequestStream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);

        var head = stream.Head;
        if (head.Method != "POST")
        {
            await stream.WriteHeadersAsync([new(":status", "405"), new("allow", "POST")], endStream: true);
            return;
        }

        var contentType = FirstValue(head.Fields, "content-type");
        if (contentType is null || !contentType.StartsWith(GrpcMediaType, StringComparison.OrdinalIgnoreCase))
        {
            await stream.WriteHeadersAsync([new(":status", "415")], endStream: true);
            return;
        }

        var mediaType = MediaType(contentType);
        await ServeCallAsync(new Http2GrpcExchangeStream(stream), mediaType, cancellationToken);
    }

    /// <summary>
    /// Serves one gRPC call over either HTTP version, whose <c>content-type</c> without its parameters is
    /// <paramref name="mediaType" />, as the remarks say.
    /// </summary>
    /// <param name="stream">The call.</param>
    /// <param name="mediaType">The <c>content-type</c> without its parameters.</param>
    /// <param name="cancellationToken">Cancelled when the client resets the stream or the connection ends.</param>
    /// <returns>A task that completes when the call is answered.</returns>
    internal async Task ServeCallAsync(GrpcExchangeStream stream, string mediaType, CancellationToken cancellationToken)
    {
        var web = GrpcWebProfile.Read(mediaType, FirstValue(stream.Fields, "accept"));
        var served = web?.IsServed ?? IsServedMediaType(mediaType);
        var writer = new GrpcResponseWriter(stream, web?.ReplyContentType ?? (served ? mediaType.ToLowerInvariant() : GrpcMediaType), web);
        LogCall(stream, web);
        GrpcCallException end;
        try
        {
            if (!served)
            {
                throw new GrpcCallException(GrpcStatus.ContentTypeNotServed);
            }

            var status = await AnswerAsync(stream, writer, web, cancellationToken);
            if (status is null)
            {
                return;
            }

            end = new GrpcCallException(status);
        }
        catch (GrpcCallException failure)
        {
            end = failure;
        }
        catch (OperationCanceledException) when (stream.IsExchangeCancelled)
        {
            context.Log.Note($"gRPC call {stream.Target} ended UNAVAILABLE: the exchange was cancelled while it was open.");
            await writer.FinishAtShutdownAsync();
            return;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || stream.HasRequestBodyEndedEarly)
        {
            context.Log.Note(stream.IsConnectionEndedByServer
                ? $"gRPC call {stream.Target} CANCELLED by the server ending the connection."
                : $"gRPC call {stream.Target} CANCELLED by the client.");
            return;
        }

        await EndCallAsync(stream, writer, end);
    }

    private void LogCall(GrpcExchangeStream head, GrpcWebProfile? web)
    {
        var names = string.Join(", ", head.Fields.Select(field => field.Key));
        context.Log.Note(web is null
            ? $"gRPC call {head.Target}, metadata: {names}"
            : $"gRPC-Web call {head.Target} ({(web.IsRequestText ? "text" : "binary")}, {head.VersionName}), metadata: {names}");
    }

    private Task EndCallAsync(GrpcExchangeStream stream, GrpcResponseWriter writer, GrpcCallException end) =>
        end.Status.IsSizeLimitRefusal
            ? WriteSizeLimitRefusalAsync(stream, writer, end)
            : writer.FinishAsync(end.Status, end.TrailerMetadata);

    // Given up on, Surl.Http2 has already abandoned the connection; only the note is left to write.
    private async Task WriteSizeLimitRefusalAsync(GrpcExchangeStream stream, GrpcResponseWriter writer, GrpcCallException end)
    {
        if (!await stream.TryWriteLimitRefusalAsync(() => writer.FinishAsync(end.Status, end.TrailerMetadata)))
        {
            context.Log.Note($"{stream.Name}: the grpc-status {end.Status.StatusValue} ({end.Status.Message}) of gRPC call {stream.Target} was not written within its {Http2ConnectionServer.FarewellWriteDeadline.TotalSeconds}-second write deadline; the connection is closed without it.");
        }
    }

    // Null when a drop rule reset the stream: nothing more is written.
    private async Task<GrpcStatus?> AnswerAsync(GrpcExchangeStream stream, GrpcResponseWriter writer, GrpcWebProfile? web, CancellationToken cancellationToken)
    {
        var head = stream;
        // gRPC-Web needs no te: trailers, its trailers being in the body (ADR-0116 amendment 2, decision 11).
        if (web is null && !Values(head.Fields, "te").Contains("trailers", StringComparer.OrdinalIgnoreCase))
        {
            throw new GrpcCallException(GrpcStatus.TeTrailersRequired);
        }

        var accountName = await AuthenticateAsync(head, cancellationToken);
        var timeout = GrpcTimeout.Read(Values(head.Fields, "grpc-timeout"));
        var encoding = GrpcMessageDecompression.ReadEncoding(FirstValue(head.Fields, "grpc-encoding"));
        var method = FindMethod(head.Target);
        var fault = await GrpcCallFaults.ApplyAsync(context with { CancellationToken = cancellationToken }, head.Target, method.Name, accountName);
        if (fault.IsDrop)
        {
            await stream.DropAsync();
            return null;
        }

        if (fault.Status is { } chosen)
        {
            throw new GrpcCallException(chosen);
        }

        var requests = new GrpcRequestReader(stream, encoding, maximumMessageLength, maximumCallLength, web is { IsRequestText: true });
        return await ServeWithinDeadlineAsync(method, requests, writer, timeout, cancellationToken);
    }

    // Returns the account the call logged in with, or null when none was named.
    private async Task<string?> AuthenticateAsync(GrpcExchangeStream head, CancellationToken cancellationToken)
    {
        var credentials = FirstValue(head.Fields, "authorization");
        if (credentials is not null && !IsBasicOrBearer(credentials))
        {
            throw new GrpcCallException(GrpcStatus.Unauthenticated);
        }

        // Judged with the exchange's token: resetting the stream must not cut a failed login's delay short.
        var verdict = await authentication.JudgeAsync(new HttpAuthenticationRequest("POST", head.Target, IsWrite: true, head.Fields), context.CancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        switch (verdict.Outcome)
        {
            case HttpAuthenticationOutcome.Proceed:
                return verdict.AccountName;
            case HttpAuthenticationOutcome.Challenge:
                throw new GrpcCallException(
                    GrpcStatus.Unauthenticated,
                    [.. verdict.WwwAuthenticateValues.Select(value => new KeyValuePair<string, string>("www-authenticate", value))]);
            default:
                throw new GrpcCallException(GrpcStatus.PermissionDenied);
        }
    }

    private GrpcMethod FindMethod(string path)
    {
        // Surl.Http2 has already refused a :path not beginning with "/" (RFC 9113 section 8.3.1).
        var segments = path.Split('/');
        if (segments.Length != 3)
        {
            throw new GrpcCallException(GrpcStatus.UnknownService);
        }

        // ADR-0116 amendment 3: a method a test scripted answers before the built-in services.
        if (scriptedMethods?.Find(segments[1], segments[2]) is { } scripted)
        {
            return scripted;
        }

        if (!services.TryGetValue(segments[1], out var service))
        {
            throw new GrpcCallException(scriptedMethods?.HasService(segments[1]) == true ? GrpcStatus.UnknownMethod : GrpcStatus.UnknownService);
        }

        return service.Methods.FirstOrDefault(method => method.Name == segments[2])
            ?? throw new GrpcCallException(GrpcStatus.UnknownMethod);
    }

    private async Task<GrpcStatus> ServeWithinDeadlineAsync(
        GrpcMethod method,
        GrpcRequestReader requests,
        GrpcResponseWriter writer,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        using var deadline = new GrpcDeadline(timeout, context.TimeProvider, cancellationToken);
        try
        {
            deadline.Token.ThrowIfCancellationRequested();
            var readRequestAsync = method.IsClientStreaming
                ? requests.ReadAsync
                : await ReadTheOneRequestAsync(requests, deadline.Token);
            var call = new GrpcCall(readRequestAsync, writer, context.TimeProvider, maximumMessageLength);
            return await method.ServeAsync(call, deadline.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && !requests.HasClientLeft)
        {
            return GrpcStatus.DeadlineExceeded;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            var status = GrpcStatus.FromException(failure);
            if (status == GrpcStatus.ServerError)
            {
                context.Log.Note($"gRPC call ended UNKNOWN: the service threw {failure.GetType().Name}: {failure.Message}");
            }

            return status;
        }
    }

    private static async Task<Func<CancellationToken, Task<ReadOnlyMemory<byte>?>>> ReadTheOneRequestAsync(
        GrpcRequestReader requests,
        CancellationToken cancellationToken)
    {
        var first = await requests.ReadAsync(cancellationToken);
        if (first is null || await requests.ReadAsync(cancellationToken) is not null)
        {
            throw new GrpcCallException(GrpcStatus.RequestCardinalityViolation);
        }

        var pending = new Queue<ReadOnlyMemory<byte>>([first.Value]);
        return _ => Task.FromResult(pending.TryDequeue(out var request) ? request : (ReadOnlyMemory<byte>?)null);
    }

    private static bool IsBasicOrBearer(string credentials) =>
        credentials.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase)
        || credentials.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

    private static string MediaType(string contentType) => contentType.Split(';', 2)[0].Trim();

    private static bool IsServedMediaType(string mediaType) =>
        mediaType.Equals(GrpcMediaType, StringComparison.OrdinalIgnoreCase)
        || mediaType.Equals(GrpcProtoMediaType, StringComparison.OrdinalIgnoreCase);

    private static string? FirstValue(IReadOnlyList<KeyValuePair<string, string>> fields, string name) => Values(fields, name).FirstOrDefault();

    private static List<string> Values(IReadOnlyList<KeyValuePair<string, string>> fields, string name) =>
        [.. fields.Where(field => field.Key == name).Select(field => field.Value)];
}
