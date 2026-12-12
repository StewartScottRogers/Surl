using Surl.Hpack;
using Surl.Http2;

namespace Surl.Extended.Protocol.Grpc;

/// <summary>A gRPC call on one HTTP/2 request stream.</summary>
/// <param name="stream">The stream.</param>
internal sealed class Http2GrpcExchangeStream(Http2RequestStream stream) : GrpcExchangeStream
{
    /// <inheritdoc />
    public override string Target => stream.Head.Target;

    /// <inheritdoc />
    public override IReadOnlyList<KeyValuePair<string, string>> Fields => stream.Head.Fields;

    /// <inheritdoc />
    public override string VersionName => "HTTP/2";

    /// <inheritdoc />
    public override string Name => $"Stream {stream.Id}";

    /// <inheritdoc />
    public override bool HasRequestBodyEndedEarly => stream.HasRequestBodyEndedEarly;

    /// <inheritdoc />
    public override bool IsExchangeCancelled => stream.IsExchangeCancelled;

    /// <inheritdoc />
    public override bool IsConnectionEndedByServer => stream.IsConnectionEndedByServer;

    /// <inheritdoc />
    public override Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken) => stream.ReadBodyAsync(cancellationToken);

    /// <inheritdoc />
    public override Task WriteHeadersAsync(IEnumerable<HpackHeaderField> fields, bool endStream) => stream.WriteHeadersAsync(fields, endStream);

    /// <inheritdoc />
    public override Task WriteDataAsync(ReadOnlyMemory<byte> data, bool endStream) => stream.WriteDataAsync(data, endStream);

    /// <inheritdoc />
    public override Task DropAsync() => stream.ResetAsync(Http2ErrorCode.InternalError, "dropped by a fault rule");

    /// <inheritdoc />
    public override Task<bool> TryWriteLimitRefusalAsync(Func<Task> writeAsync) => stream.TryWriteLimitRefusalAsync(writeAsync);

    /// <inheritdoc />
    public override Task WriteFarewellTrailersAsync(IEnumerable<HpackHeaderField> fields) => stream.WriteFarewellTrailersAsync(fields);

    /// <inheritdoc />
    public override async Task WriteFarewellBodyAsync(ReadOnlyMemory<byte> data)
    {
        if (!await stream.TryWriteFarewellDataAsync(data))
        {
            await WriteFarewellResetAsync();
        }
    }

    /// <inheritdoc />
    public override Task WriteFarewellResetAsync() => stream.WriteFarewellResetAsync(Http2ErrorCode.Cancel);
}
